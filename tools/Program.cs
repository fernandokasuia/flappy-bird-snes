using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

public static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            if (args.Length >= 3 && args[0] == "build") return Build(args[1], args[2]);
            if (args.Length >= 4 && args[0] == "test") return Tester.Run(args[1], args[2], args[3]);
            Console.WriteLine("usage: fbtool build <src.asm> <out.sfc> | test <rom> <sym> <outdir>");
            return 2;
        }
        catch (Exception e)
        {
            Console.WriteLine("ERROR: " + e.Message);
            return 1;
        }
    }

    static int Build(string src, string outRom)
    {
        var blobs = Gfx.Build();
        Console.Write(Gfx.Report);
        var asm = new Assembler(0x20000, blobs);
        if (!asm.Assemble(File.ReadAllLines(src)))
        {
            foreach (var e in asm.Errors) Console.WriteLine(e);
            return 1;
        }
        byte[] rom = asm.Rom;
        rom[0x7FDC] = 0xFF; rom[0x7FDD] = 0xFF; rom[0x7FDE] = 0; rom[0x7FDF] = 0;
        int sum = 0;
        foreach (byte b in rom) sum = (sum + b) & 0xFFFF;
        int comp = sum ^ 0xFFFF;
        rom[0x7FDC] = (byte)comp; rom[0x7FDD] = (byte)(comp >> 8);
        rom[0x7FDE] = (byte)sum; rom[0x7FDF] = (byte)(sum >> 8);
        File.WriteAllBytes(outRom, rom);
        var sb = new StringBuilder();
        foreach (var kv in asm.Sym) sb.AppendLine(kv.Key + "=" + kv.Value.ToString("X"));
        File.WriteAllText(Path.ChangeExtension(outRom, ".sym"), sb.ToString());
        for (int i = 0; i < rom.Length / 0x8000; i++) Console.WriteLine("bank " + i + ": " + asm.BankUse[i] + " / 32768 bytes");
        Console.WriteLine("checksum $" + sum.ToString("X4") + ", ROM " + rom.Length + " bytes -> " + outRom);
        return 0;
    }
}

public static class Tester
{
    static Dictionary<string, int> sym;
    static Emu emu;

    static int W8(string n) { return emu.Wram[sym[n]]; }
    static int W16(string n) { return emu.Wram[sym[n]] | (emu.Wram[sym[n] + 1] << 8); }

    static void Shot(string dir, string name)
    {
        using (var bmp = emu.Render(2)) bmp.Save(Path.Combine(dir, name), ImageFormat.Png);
        Console.WriteLine("  screenshot " + name);
    }

    static void WriteWav(string path, List<short> s)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + s.Count * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Sound.Rate); w.Write(Sound.Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(s.Count * 2);
            foreach (short v in s) w.Write(v);
        }
    }

    public static int Run(string romPath, string symPath, string outDir)
    {
        byte[] rom = File.ReadAllBytes(romPath);
        sym = new Dictionary<string, int>();
        foreach (var line in File.ReadAllLines(symPath))
        {
            int eq = line.IndexOf('=');
            if (eq > 0) sym[line.Substring(0, eq)] = Convert.ToInt32(line.Substring(eq + 1), 16);
        }
        Directory.CreateDirectory(outDir);
        emu = new Emu(rom);
        emu.Reset();
        long n = 0;
        while (!emu.Waiting) { emu.Step(); if (++n > 20000000) throw new Exception("boot never reached WAI"); }
        Console.WriteLine("boot: " + n + " instructions until first WAI");

        string[] stName = { "TITLE", "READY", "PLAY", "DYING", "OVER" };
        int lastState = -1, lastScore = -1, overFrame = -1, restarts = 0, maxScore = 0;
        long maxMain = 0;
        bool prevFlap = false;
        const int botEnd = 3200;
        for (int frame = 0; frame < 4200; frame++)
        {
            int st = W8("state");
            ushort input = 0;
            if (frame >= 100 && frame < 103) input = 0x1000;          // START on title
            if (frame >= 160 && frame < 162) input = 0x0080;          // A: begin playing
            if (st == 2 && frame < botEnd)
            {
                // simple bot: aim for the middle of the next gap
                int scroll = W16("scrollX");
                int left = (scroll + 67) & 0xFFFF;
                int p = (left >> 7) + ((left & 127) > 31 ? 1 : 0);
                int g = emu.Wram[sym["pipeGap"] + (p & 7)];
                int target = g == 0xFF ? 100 : g * 8 + 36;
                int pix = W8("birdY") == 0 ? emu.Wram[sym["birdY"] + 1] : emu.Wram[sym["birdY"] + 1];
                int vel = (short)W16("velY");
                bool flap = pix > target && vel >= 0 && !prevFlap;
                if (flap) input = 0x0080;
                prevFlap = flap;
            }
            if (frame == 900) input = 0x1000;                          // pause
            if (frame == 960) input = 0x1000;                          // unpause
            if (st == 4 && overFrame >= 0 && frame == overFrame + 100 && restarts == 0) input = 0x0080;
            if (st == 1 && restarts == 1 && overFrame >= 0 && frame == overFrame + 220) input = 0x0080;
            emu.Joy = input;
            if (Environment.GetEnvironmentVariable("FBTRACE") != null && st == 2 && frame > 160 && frame < 340)
                Console.WriteLine("  f" + frame + " scroll=" + W16("scrollX") + " y=" + emu.Wram[sym["birdY"] + 1] + " vel=" + (short)W16("velY") +
                    " gaps=" + BitConverter.ToString(emu.Wram, sym["pipeGap"], 8) + " in=" + input.ToString("X4"));
            long ins = emu.RunFrame();
            long main = ins - emu.NmiInstr;
            if (main > maxMain && st != 4) maxMain = main;

            st = W8("state");
            int score = W16("score");
            if (score > maxScore) maxScore = score;
            if (st != lastState)
            {
                Console.WriteLine("frame " + frame + ": state -> " + stName[Math.Min(st, 4)] + " (score " + score + ")");
                if (st == 4) overFrame = frame;
                if (lastState == 4 && st == 1) restarts++;
                lastState = st;
            }
            if (score != lastScore && score % 10 == 0 && score > 0) Console.WriteLine("frame " + frame + ": score " + score);
            lastScore = score;

            if (frame == 80) Shot(outDir, "1_title.png");
            if (frame == 140) Shot(outDir, "2_ready.png");
            if (frame == 400) Shot(outDir, "3_play.png");
            if (frame == 700) Shot(outDir, "4_play.png");
            if (frame == 930) Shot(outDir, "5_paused.png");
            if (frame == 1500) Shot(outDir, "6_play.png");
            if (overFrame >= 0 && frame == overFrame + 2) Shot(outDir, "7_hit.png");
            if (overFrame >= 0 && frame == overFrame + 80 && restarts == 0) Shot(outDir, "8_gameover.png");
            if (restarts == 1 && overFrame >= 0 && frame == overFrame + 200) Shot(outDir, "9_ready_again.png");
        }
        Console.WriteLine("max score reached: " + maxScore + ", best in WRAM: " + W16("best"));
        Console.WriteLine("SRAM: " + BitConverter.ToString(emu.Sram, 0, 6));
        // ---- audio checks
        foreach (var l in emu.Apu.Log) Console.WriteLine("APU " + l);
        var kc = new int[3];
        foreach (int k in emu.Apu.Kon) for (int v = 0; v < 3; v++) if ((k & (1 << v)) != 0) kc[v]++;
        Console.WriteLine("APU key-ons: flap=" + kc[0] + " point=" + kc[1] + " hit=" + kc[2] + " (total writes " + emu.Apu.Kon.Count + ")");
        Console.WriteLine("DSP: DIR=$" + emu.Apu.Dsp[0x5D].ToString("X2") + " FLG=$" + emu.Apu.Dsp[0x6C].ToString("X2") + " KOFF=$" + emu.Apu.Dsp[0x5C].ToString("X2") +
            " MVOL=$" + emu.Apu.Dsp[0x0C].ToString("X2") + " V0 pitch=$" + (emu.Apu.Dsp[0x02] | (emu.Apu.Dsp[0x03] << 8)).ToString("X4"));
        Sound.Build();
        int dirBase = emu.Apu.Dsp[0x5D] << 8;
        for (int i = 0; i < 3; i++)
        {
            int start = emu.Apu.Ram[dirBase + i * 4] | (emu.Apu.Ram[dirBase + i * 4 + 1] << 8);
            var dec = Sound.DecodeBrr(emu.Apu.Ram, start);
            short[] src = Sound.Pcm[i];
            double sig = 0, err = 0;
            for (int k = 0; k < src.Length; k++) { sig += (double)src[k] * src[k]; double e = dec[k] - src[k]; err += e * e; }
            Console.WriteLine("sample " + Sound.Names[i] + ": $" + start.ToString("X4") + ", " + dec.Count + " samples, SNR " + (10 * Math.Log10(sig / Math.Max(1, err))).ToString("F1") + " dB");
            WriteWav(Path.Combine(outDir, "sfx_" + Sound.Names[i] + ".wav"), dec);
        }
        Console.WriteLine("max DMA bytes in one NMI: " + emu.MaxDmaBytesNmi + ", max NMI instructions: " + emu.MaxNmiInstr);
        Console.WriteLine("max main-loop instructions in one frame: " + maxMain);
        if (emu.Warn.Count == 0) Console.WriteLine("no timing warnings");
        foreach (var w in emu.Warn) Console.WriteLine("WARNING: " + w);
        return 0;
    }
}
