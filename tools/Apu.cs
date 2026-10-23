using System;
using System.Collections.Generic;

// APU model for testing: the IPL boot ROM upload protocol, an SPC700 interpreter for the
// opcodes our driver uses, timer 0, and a log of every DSP register write (for rendering).
public class Apu
{
    public byte[] Ram = new byte[0x10000];
    public byte[] In = new byte[4], Out = new byte[4];
    public byte[] Dsp = new byte[128];
    public int Mode;            // 0 = IPL waiting, 1 = IPL transfer, 2 = running uploaded code
    public List<int> Kon = new List<int>();
    public List<string> Log = new List<string>();
    public List<long[]> DspLog = new List<long[]>();   // { cycle, reg, value }
    public long Cycles;
    int dest, expect, dspAddr, control, divisor = 256, t0out;
    long timerAcc;
    public int PC, A, X, Y, SP;
    bool Z, N, C;

    public Apu() { Out[0] = 0xAA; Out[1] = 0xBB; }

    public int CpuRead(int p) { if (Mode == 2) RunCycles(64); return Out[p]; }

    public void CpuWrite(int p, int v)
    {
        In[p] = (byte)v;
        if (p != 0) return;
        if (Mode == 0) { if (v == 0xCC) StartBlock(v); }
        else if (Mode == 1)
        {
            if (v == (expect & 0xFF)) { Ram[dest & 0xFFFF] = In[1]; dest++; expect++; Out[0] = (byte)v; }
            else
            {
                if (((v - (expect - 1)) & 0xFF) < 2) Log.Add("WARNING: new block/execute counter too close to last index");
                StartBlock(v);
            }
        }
    }

    void StartBlock(int v)
    {
        int addr = In[2] | (In[3] << 8);
        Out[0] = (byte)v;
        if (Mode == 1) Log.Add("IPL:   ... " + expect + " bytes");
        if (In[1] == 0) { Mode = 2; PC = addr; Log.Add("IPL: execute $" + addr.ToString("X4")); }
        else { Mode = 1; dest = addr; expect = 0; Log.Add("IPL: block to $" + addr.ToString("X4")); }
    }

    int Rd(int a)
    {
        a &= 0xFFFF;
        if (a >= 0xF4 && a <= 0xF7) return In[a - 0xF4];
        if (a == 0xF3) return Dsp[dspAddr & 0x7F];
        if (a == 0xFD) { int v = t0out; t0out = 0; return v; }
        return Ram[a];
    }

    void Wr(int a, int v)
    {
        a &= 0xFFFF; v &= 0xFF;
        if (a == 0xF1)
        {
            if ((v & 0x10) != 0) In[0] = In[1] = 0;
            if ((v & 0x20) != 0) In[2] = In[3] = 0;
            if ((v & 1) != 0 && (control & 1) == 0) { t0out = 0; timerAcc = 0; }
            control = v;
        }
        else if (a == 0xF2) dspAddr = v;
        else if (a == 0xF3)
        {
            int r = dspAddr & 0x7F;
            Dsp[r] = (byte)v;
            DspLog.Add(new long[] { Cycles, r, v });
            if (r == 0x4C) Kon.Add(v);
        }
        else if (a >= 0xF4 && a <= 0xF7) Out[a - 0xF4] = (byte)v;
        else if (a == 0xFA) divisor = v == 0 ? 256 : v;
        else Ram[a] = (byte)v;
    }

    void NZ(int v) { Z = (v & 0xFF) == 0; N = (v & 0x80) != 0; }
    void Cmp(int a, int b) { C = (a & 0xFF) >= (b & 0xFF); NZ(a - b); }
    int Imm() { int v = Ram[PC & 0xFFFF]; PC = (PC + 1) & 0xFFFF; return v; }
    int Abs() { int lo = Imm(); return lo | (Imm() << 8); }
    int Br(bool cond) { int d = (sbyte)Imm(); if (cond) { PC = (PC + d) & 0xFFFF; return 4; } return 2; }
    void Push(int v) { Ram[0x100 | SP] = (byte)v; SP = (SP - 1) & 0xFF; }
    int Pop() { SP = (SP + 1) & 0xFF; return Ram[0x100 | SP]; }
    void Adc(int v) { int r = A + v + (C ? 1 : 0); C = r > 0xFF; A = r & 0xFF; NZ(A); }

    public void RunCycles(long n)
    {
        long end = Cycles + n;
        while (Mode == 2 && Cycles < end) Step();
    }

    public int[] Trace = new int[32];
    int traceAt;

    public string TraceText()
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < 32; i++) { int pc = Trace[(traceAt + i) & 31]; sb.Append(pc.ToString("X4") + ":" + Ram[pc].ToString("X2") + " "); }
        return sb.ToString();
    }

    void Step()
    {
        Trace[traceAt++ & 31] = PC;
        int op = Imm(), t, cyc = 2;
        switch (op)
        {
            case 0x20: break;                                                       // clrp
            case 0x60: C = false; break;                                            // clrc
            case 0x80: C = true; break;                                             // setc
            case 0xCD: X = Imm(); NZ(X); break;                                     // mov x,#
            case 0x8D: Y = Imm(); NZ(Y); break;                                     // mov y,#
            case 0xE8: A = Imm(); NZ(A); break;                                     // mov a,#
            case 0xBD: SP = X; break;                                               // mov sp,x
            case 0x5D: X = A; NZ(X); break;                                         // mov x,a
            case 0x7D: A = X; NZ(A); break;                                         // mov a,x
            case 0xFD: Y = A; NZ(Y); break;                                         // mov y,a
            case 0xF5: t = Abs(); A = Rd(t + X); NZ(A); cyc = 5; break;             // mov a,!a+x
            case 0xF6: t = Abs(); A = Rd(t + Y); NZ(A); cyc = 5; break;             // mov a,!a+y
            case 0xE5: A = Rd(Abs()); NZ(A); cyc = 4; break;                        // mov a,!a
            case 0xE4: A = Rd(Imm()); NZ(A); cyc = 3; break;                        // mov a,d
            case 0xF4: A = Rd((Imm() + X) & 0xFF); NZ(A); cyc = 4; break;           // mov a,d+x
            case 0xF7: t = Imm(); t = Rd(t) | (Rd((t + 1) & 0xFF) << 8); A = Rd(t + Y); NZ(A); cyc = 6; break; // mov a,[d]+y
            case 0xC4: Wr(Imm(), A); cyc = 4; break;                                // mov d,a
            case 0xD4: Wr((Imm() + X) & 0xFF, A); cyc = 5; break;                   // mov d+x,a
            case 0x8F: t = Imm(); Wr(Imm(), t); cyc = 5; break;                     // mov d,#
            case 0x68: Cmp(A, Imm()); break;                                        // cmp a,#
            case 0x64: Cmp(A, Rd(Imm())); cyc = 3; break;                           // cmp a,d
            case 0xC8: Cmp(X, Imm()); break;                                        // cmp x,#
            case 0x04: A |= Rd(Imm()); NZ(A); cyc = 3; break;                       // or a,d
            case 0x08: A |= Imm(); NZ(A); break;                                    // or a,#
            case 0x88: Adc(Imm()); break;                                           // adc a,#
            case 0x84: Adc(Rd(Imm())); cyc = 3; break;                              // adc a,d
            case 0xA8: Adc(~Imm() & 0xFF); break;                                   // sbc a,#
            case 0x1C: C = (A & 0x80) != 0; A = (A << 1) & 0xFF; NZ(A); break;      // asl a
            case 0x9F: A = ((A >> 4) | (A << 4)) & 0xFF; NZ(A); cyc = 5; break;     // xcn a
            case 0x9C: A = (A - 1) & 0xFF; NZ(A); break;                            // dec a
            case 0x3D: X = (X + 1) & 0xFF; NZ(X); break;                            // inc x
            case 0xFC: Y = (Y + 1) & 0xFF; NZ(Y); break;                            // inc y
            case 0xAB: t = Imm(); Wr(t, Rd(t) + 1); NZ(Rd(t)); cyc = 4; break;     // inc d
            case 0xF0: cyc = Br(Z); break;                                          // beq
            case 0xD0: cyc = Br(!Z); break;                                         // bne
            case 0x90: cyc = Br(!C); break;                                         // bcc
            case 0x30: cyc = Br(N); break;                                          // bmi
            case 0x2F: cyc = Br(true); break;                                       // bra
            case 0x3F: t = Abs(); Push(PC >> 8); Push(PC & 0xFF); PC = t; cyc = 8; break;   // call
            case 0x6F: t = Pop(); PC = t | (Pop() << 8); cyc = 5; break;            // ret
            case 0x2D: Push(A); cyc = 4; break;                                     // push a
            case 0xAE: A = Pop(); cyc = 4; break;                                   // pop a
            case 0x6D: Push(Y); cyc = 4; break;                                     // push y
            case 0xEE: Y = Pop(); cyc = 4; break;                                   // pop y
            case 0x5F:                                                              // jmp !a
                PC = Abs(); cyc = 3;
                if (PC == 0xFFC0 && (control & 0x80) != 0)
                {
                    Mode = 0; Out[0] = 0xAA; Out[1] = 0xBB;
                    Log.Add("driver re-entered the IPL boot ROM");
                }
                break;
            default: throw new Exception("SPC700 opcode $" + op.ToString("X2") + " not modelled at $" + ((PC - 1) & 0xFFFF).ToString("X4") +
                "\nlog: " + string.Join(" | ", Log) + "\ntrace: " + TraceText() + "\nA=" + A.ToString("X2") + " X=" + X.ToString("X2") + " Y=" + Y.ToString("X2") + " SP=" + SP.ToString("X2"));
        }
        Cycles += cyc;
        if ((control & 1) != 0)
        {
            timerAcc += cyc;
            long period = 128L * divisor;
            while (timerAcc >= period) { timerAcc -= period; t0out = (t0out + 1) & 15; }
        }
    }
}

// Approximate S-DSP: BRR decoding, pitch, ADSR/GAIN envelopes, volumes. 32 kHz mono output.
public static class DspRender
{
    static readonly int[] Rates = { 0, 2048, 1536, 1280, 1024, 768, 640, 512, 384, 320, 256, 192, 160, 128, 96, 80, 64, 48, 40, 32, 24, 20, 16, 12, 10, 8, 6, 5, 4, 3, 2, 1 };

    class V { public bool On; public int Addr, Pos, Counter, Env, Mode, P1, P2, Hdr, RateCnt; public int[] Buf = new int[16]; }

    public static short[] Render(byte[] ram, List<long[]> log, long endCycle)
    {
        var r = new byte[128];
        var vs = new V[8];
        for (int i = 0; i < 8; i++) vs[i] = new V();
        long n = endCycle / 32;
        var o = new short[n];
        int li = 0;
        for (long smp = 0; smp < n; smp++)
        {
            long cyc = smp * 32;
            while (li < log.Count && log[li][0] <= cyc)
            {
                int reg = (int)log[li][1], val = (int)log[li][2];
                r[reg] = (byte)val;
                if (reg == 0x4C) for (int v = 0; v < 8; v++) if ((val & (1 << v)) != 0) Start(vs[v], v, r, ram);
                li++;
            }
            bool reset = (r[0x6C] & 0x80) != 0;
            int mix = 0;
            for (int v = 0; v < 8; v++)
            {
                var s = vs[v];
                if (!s.On) continue;
                if (reset) { s.On = false; continue; }
                if ((r[0x5C] & (1 << v)) != 0) s.Mode = 3;
                Envelope(s, r, v);
                if (!s.On) continue;
                int outv = s.Buf[s.Pos] * s.Env >> 11;
                mix += (outv * (sbyte)r[v * 16] >> 7) + (outv * (sbyte)r[v * 16 + 1] >> 7);
                int pitch = r[v * 16 + 2] | ((r[v * 16 + 3] & 0x3F) << 8);
                s.Counter += pitch;
                while (s.Counter >= 0x1000 && s.On)
                {
                    s.Counter -= 0x1000;
                    if (++s.Pos == 16)
                    {
                        if ((s.Hdr & 1) != 0)
                        {
                            if ((s.Hdr & 2) == 0) { s.On = false; break; }
                            int d = (r[0x5D] << 8) + r[v * 16 + 4] * 4;
                            s.Addr = ram[(d + 2) & 0xFFFF] | (ram[(d + 3) & 0xFFFF] << 8);
                        }
                        else s.Addr += 9;
                        s.Hdr = Sound.DecodeBlock(ram, s.Addr, s.Buf, ref s.P1, ref s.P2);
                        s.Pos = 0;
                    }
                }
            }
            mix /= 2;
            mix = mix * (sbyte)r[0x0C] >> 7;
            if ((r[0x6C] & 0x40) != 0) mix = 0;
            o[smp] = (short)Math.Max(-32768, Math.Min(32767, mix));
        }
        return o;
    }

    static void Start(V s, int v, byte[] r, byte[] ram)
    {
        int d = (r[0x5D] << 8) + r[v * 16 + 4] * 4;
        s.Addr = ram[d & 0xFFFF] | (ram[(d + 1) & 0xFFFF] << 8);
        s.P1 = s.P2 = 0;
        s.Hdr = Sound.DecodeBlock(ram, s.Addr, s.Buf, ref s.P1, ref s.P2);
        s.Pos = 0; s.Counter = 0; s.Env = 0; s.Mode = 0; s.RateCnt = 0; s.On = true;
    }

    static bool Tick(V s, int rate)
    {
        int period = Rates[rate & 31];
        if (period == 0) return false;
        if (++s.RateCnt >= period) { s.RateCnt = 0; return true; }
        return false;
    }

    static void Envelope(V s, byte[] r, int v)
    {
        int adsr1 = r[v * 16 + 5], adsr2 = r[v * 16 + 6], gain = r[v * 16 + 7];
        if (s.Mode == 3) { s.Env -= 8; if (s.Env <= 0) { s.Env = 0; s.On = false; } return; }
        if ((adsr1 & 0x80) == 0)
        {
            if ((gain & 0x80) == 0) s.Env = (gain & 0x7F) << 4;
            return;
        }
        if (s.Mode == 0)
        {
            int rate = (adsr1 & 15) * 2 + 1;
            if (Tick(s, rate)) s.Env += rate == 31 ? 1024 : 32;
            if (s.Env >= 0x7FF) { s.Env = 0x7FF; s.Mode = 1; }
        }
        else if (s.Mode == 1)
        {
            if (Tick(s, ((adsr1 >> 4) & 7) * 2 + 16)) s.Env -= ((s.Env - 1) >> 8) + 1;
            if ((s.Env >> 8) <= (adsr2 >> 5)) s.Mode = 2;
        }
        else if (Tick(s, adsr2 & 31)) s.Env -= ((s.Env - 1) >> 8) + 1;
        if (s.Env < 0) s.Env = 0;
    }
}
