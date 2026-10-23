using System;
using System.Collections.Generic;

// Builds the APU image uploaded to audio RAM at $0200:
//   $0200 SPC700 driver, $0300 sample directory, $0400 BRR samples.
// Driver protocol: CPU writes a voice mask to $2141, then a new counter value to $2140;
// the driver keys on those voices. Voice 0 = flap, 1 = point, 2 = hit.
public static class Sound
{
    public const int Rate = 16000;
    public const int Org = 0x0200;
    public static short[][] Pcm;
    public static string[] Names = { "flap", "point", "hit" };

    public static byte[] Build()
    {
        Pcm = new[] { Flap(), Point(), Hit() };
        var img = new byte[0x200];
        byte[] drv = Driver();
        if (drv.Length > 0x100) throw new Exception("SPC driver too large");
        Buffer.BlockCopy(drv, 0, img, 0, drv.Length);
        var data = new List<byte>(img);
        int addr = 0x0400;
        for (int i = 0; i < Pcm.Length; i++)
        {
            byte[] brr = Brr(Pcm[i]);
            int dir = 0x100 + i * 4;
            data[dir] = (byte)addr; data[dir + 1] = (byte)(addr >> 8);
            data[dir + 2] = (byte)addr; data[dir + 3] = (byte)(addr >> 8);
            data.AddRange(brr);
            addr += brr.Length;
        }
        if (addr > 0xFF00) throw new Exception("audio RAM overflow");
        Gfx.Report += "APU image: " + data.Count + " bytes ($0200-$" + (addr - 1).ToString("X4") + ")\n";
        return data.ToArray();
    }

    // ------------------------------------------------ SPC700 driver
    class SpcAsm
    {
        public List<byte> B = new List<byte>();
        Dictionary<string, int> lab = new Dictionary<string, int>();
        List<KeyValuePair<int, string>> rel = new List<KeyValuePair<int, string>>(), abs = new List<KeyValuePair<int, string>>();
        public void L(string n) { lab[n] = Org + B.Count; }
        public void E(params int[] x) { foreach (int v in x) B.Add((byte)v); }
        public void Rel(int op, string t) { E(op); rel.Add(new KeyValuePair<int, string>(B.Count, t)); E(0); }
        public void Abs(int op, string t) { E(op); abs.Add(new KeyValuePair<int, string>(B.Count, t)); E(0, 0); }
        public byte[] Done()
        {
            foreach (var r in rel)
            {
                int d = lab[r.Value] - (Org + r.Key + 1);
                if (d < -128 || d > 127) throw new Exception("SPC branch out of range");
                B[r.Key] = (byte)d;
            }
            foreach (var a in abs) { B[a.Key] = (byte)lab[a.Value]; B[a.Key + 1] = (byte)(lab[a.Value] >> 8); }
            return B.ToArray();
        }
    }

    static byte[] Driver()
    {
        var s = new SpcAsm();
        s.E(0x20);                      // clrp
        s.E(0xCD, 0xEF);                // mov x,#$EF
        s.E(0xBD);                      // mov sp,x
        s.E(0xCD, 0x00);                // mov x,#0
        s.L("init");
        s.Abs(0xF5, "table");           // mov a,!table+x
        s.E(0x68, 0xFF);                // cmp a,#$FF
        s.Rel(0xF0, "done");            // beq done
        s.E(0xC4, 0xF2);                // mov $F2,a   (DSP address)
        s.E(0x3D);                      // inc x
        s.Abs(0xF5, "table");           // mov a,!table+x
        s.E(0xC4, 0xF3);                // mov $F3,a   (DSP data)
        s.E(0x3D);                      // inc x
        s.Rel(0x2F, "init");            // bra init
        s.L("done");
        s.E(0x8F, 0x30, 0xF1);          // mov $F1,#$30  (clear input ports)
        s.E(0x8F, 0x00, 0x00);          // mov $00,#0    (last command counter)
        s.L("main");
        s.E(0xE4, 0xF4);                // mov a,$F4
        s.E(0x64, 0xF4);                // cmp a,$F4     (read twice: port may change mid-read)
        s.Rel(0xD0, "main");            // bne main
        s.E(0x64, 0x00);                // cmp a,$00
        s.Rel(0xF0, "main");            // beq main
        s.E(0xC4, 0x00);                // mov $00,a
        s.E(0xE4, 0xF5);                // mov a,$F5     (voice mask)
        s.E(0x8F, 0x4C, 0xF2);          // mov $F2,#$4C  (KON)
        s.E(0xC4, 0xF3);                // mov $F3,a
        s.Rel(0x2F, "main");            // bra main
        s.L("table");
        var t = new List<int> {
            0x6C, 0x60,                 // FLG: mute, echo writes off
            0x5C, 0xFF,                 // KOFF all
            0x0C, 0x7F, 0x1C, 0x7F,     // main volume
            0x2C, 0x00, 0x3C, 0x00,     // echo volume
            0x4D, 0x00, 0x3D, 0x00, 0x2D, 0x00, // no echo, noise, pitch mod
            0x7D, 0x00, 0x6D, 0xFF,     // echo delay 0
            0x5D, 0x03,                 // sample directory at $0300
        };
        for (int v = 0; v < 3; v++)
        {
            int b = v << 4;
            t.AddRange(new[] { b + 0, 0x60, b + 1, 0x60, b + 2, 0x00, b + 3, 0x08, b + 4, v, b + 5, 0x00, b + 7, 0x7F });
        }
        t.AddRange(new[] { 0x5C, 0x00, 0x6C, 0x20, 0xFF });   // KOFF off, unmute
        foreach (int x in t) s.E(x);
        return s.Done();
    }

    // ------------------------------------------------ synthesis (16 kHz mono)
    static short[] Normalize(double[] d)
    {
        double peak = 1e-9;
        foreach (double v in d) peak = Math.Max(peak, Math.Abs(v));
        var r = new short[d.Length];
        for (int i = 0; i < d.Length; i++) r[i] = (short)Math.Round(d[i] / peak * 11000);
        return r;
    }

    static short[] Flap()   // short airy "swoosh"
    {
        int n = (int)(0.17 * Rate);
        var d = new double[n]; var rnd = new Random(3);
        double lp = 0, lp2 = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)n;
            double env = t < 0.2 ? t / 0.2 : Math.Pow(1 - (t - 0.2) / 0.8, 2);
            double a = 0.06 + 0.30 * Math.Sin(Math.PI * t);
            double w = rnd.NextDouble() * 2 - 1;
            lp += a * (w - lp); lp2 += a * (lp - lp2);
            d[i] = (lp - 0.6 * lp2) * env;
        }
        return Normalize(d);
    }

    static short[] Point()  // two-note "ding"
    {
        int n = (int)(0.34 * Rate);
        var d = new double[n]; double ph = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            double f = t < 0.075 ? 1318.5 : 1760.0;
            ph += 2 * Math.PI * f / Rate;
            double env = (t < 0.075 ? 1.0 : Math.Exp(-(t - 0.075) * 9)) * Math.Min(1, t / 0.003);
            d[i] = (Math.Sin(ph) + 0.25 * Math.Sin(3 * ph)) * env;
        }
        return Normalize(d);
    }

    static short[] Hit()    // thump + noise crack
    {
        int n = (int)(0.32 * Rate);
        var d = new double[n]; var rnd = new Random(9);
        double ph = 0, lp = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            double f = 150 * Math.Exp(-t * 7) + 55;
            ph += 2 * Math.PI * f / Rate;
            double tone = Math.Sin(ph) * Math.Exp(-t * 9);
            lp += 0.45 * ((rnd.NextDouble() * 2 - 1) - lp);
            double noise = lp * Math.Exp(-t * 35);
            d[i] = (0.9 * tone + 0.7 * noise) * Math.Min(1, t / 0.002);
        }
        return Normalize(d);
    }

    // ------------------------------------------------ BRR encoder (filters 0/1, brute force)
    public static byte[] Brr(short[] pcm)
    {
        int len = (pcm.Length + 15) / 16 * 16 + 16;
        var s = new int[len];
        for (int i = 0; i < pcm.Length; i++) s[i] = pcm[i];
        var o = new List<byte>();
        int p1 = 0, p2 = 0, blocks = len / 16;
        for (int blk = 0; blk < blocks; blk++)
        {
            double bestE = double.MaxValue; int bestF = 0, bestSh = 0, bq1 = 0, bq2 = 0;
            int[] bestN = null;
            for (int f = 0; f <= (blk == 0 ? 0 : 1); f++)
                for (int sh = 0; sh <= 12; sh++)
                {
                    int q1 = p1, q2 = p2; double e = 0; var nib = new int[16];
                    for (int k = 0; k < 16; k++)
                    {
                        int x = s[blk * 16 + k];
                        int pred = f == 1 ? q1 + ((-q1) >> 4) : 0;
                        int n = (int)Math.Round((x - pred) * 2.0 / (1 << sh));
                        n = Math.Max(-8, Math.Min(7, n));
                        int dv = ((n << sh) >> 1) + pred;
                        dv = Math.Max(-32768, Math.Min(32767, dv));
                        e += (double)(dv - x) * (dv - x);
                        nib[k] = n; q2 = q1; q1 = dv;
                    }
                    if (e < bestE) { bestE = e; bestF = f; bestSh = sh; bestN = nib; bq1 = q1; bq2 = q2; }
                }
            o.Add((byte)((bestSh << 4) | (bestF << 2) | (blk == blocks - 1 ? 1 : 0)));
            for (int k = 0; k < 16; k += 2) o.Add((byte)(((bestN[k] & 0xF) << 4) | (bestN[k + 1] & 0xF)));
            p1 = bq1; p2 = bq2;
        }
        return o.ToArray();
    }

    // decoder (same rules as the DSP, used by the tester)
    public static List<short> DecodeBrr(byte[] ram, int addr)
    {
        var r = new List<short>(); int p1 = 0, p2 = 0;
        while (true)
        {
            int hdr = ram[addr & 0xFFFF], sh = hdr >> 4, f = (hdr >> 2) & 3;
            for (int k = 0; k < 16; k++)
            {
                int b = ram[(addr + 1 + k / 2) & 0xFFFF];
                int n = (k & 1) == 0 ? b >> 4 : b & 0xF;
                if (n >= 8) n -= 16;
                int dv = sh <= 12 ? (n << sh) >> 1 : (n < 0 ? -2048 : 0);
                if (f == 1) dv += p1 + ((-p1) >> 4);
                else if (f == 2) dv += 2 * p1 + ((-3 * p1) >> 5) - p2 + (p2 >> 4);
                else if (f == 3) dv += 2 * p1 + ((-13 * p1) >> 6) - p2 + ((3 * p2) >> 4);
                dv = Math.Max(-32768, Math.Min(32767, dv));
                r.Add((short)dv); p2 = p1; p1 = dv;
            }
            addr += 9;
            if ((hdr & 1) != 0) break;
            if (r.Count > 200000) throw new Exception("BRR without end flag");
        }
        return r;
    }
}
