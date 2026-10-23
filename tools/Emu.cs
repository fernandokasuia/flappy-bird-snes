using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

// APU model: the IPL boot ROM upload protocol, then an SPC700 interpreter
// for the opcodes the sound driver uses. Logs DSP key-on writes.
public class Apu
{
    public byte[] Ram = new byte[0x10000];
    public byte[] In = new byte[4], Out = new byte[4];
    public byte[] Dsp = new byte[128];
    public int Mode;            // 0 = IPL waiting, 1 = IPL transfer, 2 = running uploaded code
    public List<int> Kon = new List<int>();
    public List<string> Log = new List<string>();
    int dest, expect, dspAddr;
    public int PC, A, X, SP;
    bool Z, N, C;

    public Apu() { Out[0] = 0xAA; Out[1] = 0xBB; }

    public int CpuRead(int p) { if (Mode == 2) Run(20); return Out[p]; }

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
                if (((v - (expect - 1)) & 0xFF) < 2 && In[1] == 0) Log.Add("WARNING: execute counter too close to last index");
                StartBlock(v);
            }
        }
    }

    void StartBlock(int v)
    {
        int addr = In[2] | (In[3] << 8);
        Out[0] = (byte)v;
        if (In[1] == 0) { Mode = 2; PC = addr; Log.Add("IPL: execute $" + addr.ToString("X4") + " after " + expect + " bytes"); }
        else { Mode = 1; dest = addr; expect = 0; Log.Add("IPL: block to $" + addr.ToString("X4")); }
    }

    int Rd(int a)
    {
        if (a >= 0xF4 && a <= 0xF7) return In[a - 0xF4];
        if (a == 0xF3) return Dsp[dspAddr & 0x7F];
        return Ram[a & 0xFFFF];
    }

    void Wr(int a, int v)
    {
        v &= 0xFF;
        if (a == 0xF1) { if ((v & 0x10) != 0) In[0] = In[1] = 0; if ((v & 0x20) != 0) In[2] = In[3] = 0; }
        else if (a == 0xF2) dspAddr = v;
        else if (a == 0xF3) { Dsp[dspAddr & 0x7F] = (byte)v; if ((dspAddr & 0x7F) == 0x4C) Kon.Add(v); }
        else if (a >= 0xF4 && a <= 0xF7) Out[a - 0xF4] = (byte)v;
        else Ram[a & 0xFFFF] = (byte)v;
    }

    void NZ(int v) { Z = (v & 0xFF) == 0; N = (v & 0x80) != 0; }
    void Cmp(int a, int b) { C = a >= b; NZ(a - b); }
    int Imm() { return Ram[PC++ & 0xFFFF]; }
    void Br(bool cond) { int d = (sbyte)Imm(); if (cond) PC = (PC + d) & 0xFFFF; }

    public void Run(int n)
    {
        if (Mode != 2) return;
        for (int i = 0; i < n; i++)
        {
            int op = Imm(), t;
            switch (op)
            {
                case 0x20: break;                                   // clrp
                case 0xCD: X = Imm(); NZ(X); break;                 // mov x,#
                case 0xBD: SP = X; break;                           // mov sp,x
                case 0xF5: t = Imm(); t |= Imm() << 8; A = Rd((t + X) & 0xFFFF); NZ(A); break; // mov a,!a+x
                case 0x68: Cmp(A, Imm()); break;                    // cmp a,#
                case 0x64: Cmp(A, Rd(Imm())); break;                // cmp a,d
                case 0xF0: Br(Z); break;                            // beq
                case 0xD0: Br(!Z); break;                           // bne
                case 0x2F: Br(true); break;                         // bra
                case 0xC4: Wr(Imm(), A); break;                     // mov d,a
                case 0x3D: X = (X + 1) & 0xFF; NZ(X); break;        // inc x
                case 0x8F: t = Imm(); Wr(Imm(), t); break;          // mov d,#
                case 0xE4: A = Rd(Imm()); NZ(A); break;             // mov a,d
                default: throw new Exception("SPC700 opcode $" + op.ToString("X2") + " not modelled at $" + ((PC - 1) & 0xFFFF).ToString("X4"));
            }
        }
    }
}
// Minimal SNES emulator used only for automated testing of the ROM:
// full 65816 core (binary mode), LoROM mapping, DMA, VRAM/CGRAM/OAM,
// and a mode-1 renderer. Flags VRAM/CGRAM/OAM writes outside vblank.
public class Emu
{
    public byte[] Rom;
    public byte[] Wram = new byte[0x20000];
    public byte[] Sram = new byte[0x800];
    public int A, X, Y, S, D, DB, PB, PC, P;
    public bool E, Waiting;
    public int NmiDepth;
    public long Instr, NmiInstr, MaxNmiInstr;
    public int DmaBytesNmi, MaxDmaBytesNmi;
    public List<string> Warn = new List<string>();

    public ushort[] Vram = new ushort[0x8000];
    public ushort[] Cgram = new ushort[256];
    public byte[] Oam = new byte[544];
    public int Inidisp = 0x80, Obsel, Bgmode, Bg12nba, Bg34nba, Vmain, Vaddr, Cgaddr, Cglatch, OamL, OamH, OamAddr;
    public int Tm, Cgwsel, Cgadsub, ColR, ColG, ColB, Nmitimen, Wmadd, ScrollLatch;
    public bool CgHi, NmiFlag;
    public int[] Bgsc = new int[4], Hofs = new int[4], Vofs = new int[4];
    public byte[] DmaR = new byte[0x80];
    public ushort Joy;
    public Apu Apu = new Apu();

    const int FC = 1, FZ = 2, FI = 4, FD = 8, FX = 0x10, FM = 0x20, FV = 0x40, FN = 0x80;

    public Emu(byte[] rom) { Rom = rom; }

    bool M8 { get { return (P & FM) != 0; } }
    bool X8 { get { return (P & FX) != 0; } }

    string Loc() { return PB.ToString("X2") + ":" + PC.ToString("X4"); }

    // ------------------------------------------------ memory
    public int Read(int addr)
    {
        int bank = (addr >> 16) & 0xFF, a = addr & 0xFFFF;
        if (bank == 0x7E || bank == 0x7F) return Wram[((bank - 0x7E) << 16) | a];
        if (bank >= 0x70 && bank <= 0x7D && a < 0x8000) return Sram[a & 0x7FF];
        if ((bank & 0x7F) < 0x40)
        {
            if (a < 0x2000) return Wram[a];
            if (a >= 0x2140 && a < 0x2180) return Apu.CpuRead(a & 3);
            if (a >= 0x2100 && a < 0x2200) return 0;
            if (a >= 0x4000 && a < 0x4400) return RegRead(a);
            if (a < 0x8000) return 0;
        }
        if (a >= 0x8000) return Rom[((bank & 0x7F) * 0x8000 + (a - 0x8000)) % Rom.Length];
        return 0;
    }

    public void Write(int addr, int v)
    {
        v &= 0xFF;
        int bank = (addr >> 16) & 0xFF, a = addr & 0xFFFF;
        if (bank == 0x7E || bank == 0x7F) { Wram[((bank - 0x7E) << 16) | a] = (byte)v; return; }
        if (bank >= 0x70 && bank <= 0x7D && a < 0x8000) { Sram[a & 0x7FF] = (byte)v; return; }
        if ((bank & 0x7F) < 0x40)
        {
            if (a < 0x2000) { Wram[a] = (byte)v; return; }
            if (a >= 0x2140 && a < 0x2180) { Apu.CpuWrite(a & 3, v); return; }
            if (a >= 0x2100 && a < 0x2200) { PpuWrite(a, v); return; }
            if (a >= 0x4000 && a < 0x4400) { RegWrite(a, v); return; }
        }
        if (a >= 0x8000) Warn.Add("write to ROM " + addr.ToString("X6") + " at " + Loc());
    }

    int Read16(int a) { return Read(a) | (Read((a + 1) & 0xFFFFFF) << 8); }
    int Read24(int a) { return Read16(a) | (Read((a + 2) & 0xFFFFFF) << 16); }

    int RegRead(int a)
    {
        if (a == 0x4210) { int v = (NmiFlag ? 0x80 : 0) | 0x02; NmiFlag = false; return v; }
        if (a == 0x4212) return 0;
        if (a == 0x4218) return Joy & 0xFF;
        if (a == 0x4219) return Joy >> 8;
        if (a >= 0x4300 && a < 0x4380) return DmaR[a - 0x4300];
        return 0;
    }

    void RegWrite(int a, int v)
    {
        if (a == 0x4200) Nmitimen = v;
        else if (a == 0x420B) DoDma(v);
        else if (a >= 0x4300 && a < 0x4380) DmaR[a - 0x4300] = (byte)v;
    }

    static readonly int[][] DmaPat = { new[] { 0 }, new[] { 0, 1 }, new[] { 0, 0 }, new[] { 0, 0, 1, 1 }, new[] { 0, 1, 2, 3 }, new[] { 0, 1, 0, 1 }, new[] { 0, 0 }, new[] { 0, 0, 1, 1 } };

    void DoDma(int mask)
    {
        for (int ch = 0; ch < 8; ch++)
        {
            if ((mask & (1 << ch)) == 0) continue;
            int r = ch * 16;
            int dmap = DmaR[r], bbad = DmaR[r + 1];
            int addr = DmaR[r + 2] | (DmaR[r + 3] << 8), bnk = DmaR[r + 4];
            int count = DmaR[r + 5] | (DmaR[r + 6] << 8);
            if (count == 0) count = 0x10000;
            if ((dmap & 0x80) != 0) throw new Exception("B->A DMA not supported");
            int[] pat = DmaPat[dmap & 7];
            for (int i = 0; i < count; i++)
            {
                int v = Read((bnk << 16) | addr);
                Write(0x2100 + ((bbad + pat[i % pat.Length]) & 0xFF), v);
                if ((dmap & 8) == 0) addr = (dmap & 0x10) != 0 ? (addr - 1) & 0xFFFF : (addr + 1) & 0xFFFF;
            }
            DmaR[r + 2] = (byte)addr; DmaR[r + 3] = (byte)(addr >> 8); DmaR[r + 5] = 0; DmaR[r + 6] = 0;
            if (NmiDepth > 0) DmaBytesNmi += count;
        }
    }

    void CheckVblank(string what)
    {
        if ((Inidisp & 0x80) == 0 && NmiDepth == 0 && Warn.Count < 50) Warn.Add(what + " write outside vblank at " + Loc());
    }

    int VInc() { int m = Vmain & 3; return m == 0 ? 1 : (m == 1 ? 32 : 128); }

    void PpuWrite(int a, int v)
    {
        switch (a)
        {
            case 0x2100: Inidisp = v; break;
            case 0x2101: Obsel = v; break;
            case 0x2102: OamL = v; OamAddr = ((OamH & 1) << 9) | (OamL << 1); break;
            case 0x2103: OamH = v; OamAddr = ((OamH & 1) << 9) | (OamL << 1); break;
            case 0x2104:
                CheckVblank("OAM");
                if (OamAddr < 512) Oam[OamAddr] = (byte)v; else Oam[512 + (OamAddr & 31)] = (byte)v;
                OamAddr = (OamAddr + 1) & 0x3FF; break;
            case 0x2105: Bgmode = v; break;
            case 0x2107: case 0x2108: case 0x2109: case 0x210A: Bgsc[a - 0x2107] = v; break;
            case 0x210B: Bg12nba = v; break;
            case 0x210C: Bg34nba = v; break;
            case 0x2115: Vmain = v; break;
            case 0x2116: Vaddr = (Vaddr & 0xFF00) | v; break;
            case 0x2117: Vaddr = (Vaddr & 0x00FF) | (v << 8); break;
            case 0x2118:
                CheckVblank("VRAM");
                Vram[Vaddr & 0x7FFF] = (ushort)((Vram[Vaddr & 0x7FFF] & 0xFF00) | v);
                if ((Vmain & 0x80) == 0) Vaddr = (Vaddr + VInc()) & 0xFFFF; break;
            case 0x2119:
                CheckVblank("VRAM");
                Vram[Vaddr & 0x7FFF] = (ushort)((Vram[Vaddr & 0x7FFF] & 0x00FF) | (v << 8));
                if ((Vmain & 0x80) != 0) Vaddr = (Vaddr + VInc()) & 0xFFFF; break;
            case 0x2121: Cgaddr = v; CgHi = false; break;
            case 0x2122:
                CheckVblank("CGRAM");
                if (!CgHi) { Cglatch = v; CgHi = true; }
                else { Cgram[Cgaddr] = (ushort)(((v << 8) | Cglatch) & 0x7FFF); Cgaddr = (Cgaddr + 1) & 0xFF; CgHi = false; }
                break;
            case 0x212C: Tm = v; break;
            case 0x2130: Cgwsel = v; break;
            case 0x2131: Cgadsub = v; break;
            case 0x2132:
                if ((v & 0x20) != 0) ColR = v & 31;
                if ((v & 0x40) != 0) ColG = v & 31;
                if ((v & 0x80) != 0) ColB = v & 31;
                break;
            case 0x2180: Wram[Wmadd & 0x1FFFF] = (byte)v; Wmadd = (Wmadd + 1) & 0x1FFFF; break;
            case 0x2181: Wmadd = (Wmadd & 0x1FF00) | v; break;
            case 0x2182: Wmadd = (Wmadd & 0x100FF) | (v << 8); break;
            case 0x2183: Wmadd = (Wmadd & 0xFFFF) | ((v & 1) << 16); break;
            default:
                if (a >= 0x210D && a <= 0x2114)
                {
                    int i = a - 0x210D, bg = i >> 1;
                    int val = ((v << 8) | ScrollLatch) & 0x3FF;
                    ScrollLatch = v;
                    if ((i & 1) == 0) Hofs[bg] = val; else Vofs[bg] = val;
                }
                break;
        }
    }

    // ------------------------------------------------ CPU
    int Fetch8() { int v = Read((PB << 16) | PC); PC = (PC + 1) & 0xFFFF; return v; }
    int Fetch16() { int lo = Fetch8(); return lo | (Fetch8() << 8); }
    int Fetch24() { int lo = Fetch16(); return lo | (Fetch8() << 16); }

    void Push8(int v) { Write(S, v); S = E ? (0x100 | ((S - 1) & 0xFF)) : ((S - 1) & 0xFFFF); }
    int Pull8() { S = E ? (0x100 | ((S + 1) & 0xFF)) : ((S + 1) & 0xFFFF); return Read(S); }
    void Push16(int v) { Push8((v >> 8) & 0xFF); Push8(v & 0xFF); }
    int Pull16() { int lo = Pull8(); return lo | (Pull8() << 8); }

    void ApplyFlags()
    {
        if (E) P |= FM | FX;
        if (X8) { X &= 0xFF; Y &= 0xFF; }
    }

    void NZ(int v, bool b8)
    {
        P &= ~(FN | FZ);
        if (b8) { v &= 0xFF; if (v == 0) P |= FZ; if ((v & 0x80) != 0) P |= FN; }
        else { v &= 0xFFFF; if (v == 0) P |= FZ; if ((v & 0x8000) != 0) P |= FN; }
    }

    int Acc { get { return M8 ? (A & 0xFF) : A; } }
    void SetA(int v) { if (M8) A = (A & 0xFF00) | (v & 0xFF); else A = v & 0xFFFF; }

    int Addr(AM m)
    {
        int o;
        switch (m)
        {
            case AM.Dp: return (D + Fetch8()) & 0xFFFF;
            case AM.DpX: return (D + Fetch8() + X) & 0xFFFF;
            case AM.DpY: return (D + Fetch8() + Y) & 0xFFFF;
            case AM.Abs: return (DB << 16) | Fetch16();
            case AM.AbsX: return ((DB << 16) + Fetch16() + X) & 0xFFFFFF;
            case AM.AbsY: return ((DB << 16) + Fetch16() + Y) & 0xFFFFFF;
            case AM.Long: return Fetch24();
            case AM.LongX: return (Fetch24() + X) & 0xFFFFFF;
            case AM.DpInd: o = (D + Fetch8()) & 0xFFFF; return (DB << 16) | Read16(o);
            case AM.DpIndX: o = (D + Fetch8() + X) & 0xFFFF; return (DB << 16) | Read16(o);
            case AM.DpIndY: o = (D + Fetch8()) & 0xFFFF; return (((DB << 16) | Read16(o)) + Y) & 0xFFFFFF;
            case AM.DpIndL: o = (D + Fetch8()) & 0xFFFF; return Read24(o);
            case AM.DpIndLY: o = (D + Fetch8()) & 0xFFFF; return (Read24(o) + Y) & 0xFFFFFF;
            case AM.Sr: return (S + Fetch8()) & 0xFFFF;
            case AM.SrIndY: o = (S + Fetch8()) & 0xFFFF; return (((DB << 16) | Read16(o)) + Y) & 0xFFFFFF;
        }
        throw new Exception("bad addressing mode " + m + " at " + Loc());
    }

    int LoadM(AM m) { if (m == AM.Imm) return M8 ? Fetch8() : Fetch16(); int a = Addr(m); return M8 ? Read(a) : Read16(a); }
    int LoadX(AM m) { if (m == AM.Imm) return X8 ? Fetch8() : Fetch16(); int a = Addr(m); return X8 ? Read(a) : Read16(a); }
    void Store(int a, int v, bool b8) { Write(a, v & 0xFF); if (!b8) Write((a + 1) & 0xFFFFFF, (v >> 8) & 0xFF); }

    void Adc(int v)
    {
        if ((P & FD) != 0) throw new Exception("decimal mode not supported at " + Loc());
        int c = P & FC;
        P &= ~(FC | FV);
        if (M8)
        {
            int a = A & 0xFF, r = a + v + c;
            if (r > 0xFF) P |= FC;
            if ((~(a ^ v) & (a ^ r) & 0x80) != 0) P |= FV;
            SetA(r); NZ(r, true);
        }
        else
        {
            int a = A, r = a + v + c;
            if (r > 0xFFFF) P |= FC;
            if ((~(a ^ v) & (a ^ r) & 0x8000) != 0) P |= FV;
            SetA(r); NZ(r, false);
        }
    }

    void Cmp(int reg, int v, bool b8)
    {
        int mask = b8 ? 0xFF : 0xFFFF;
        reg &= mask;
        if (reg >= v) P |= FC; else P &= ~FC;
        NZ((reg - v) & mask, b8);
    }

    void Branch(bool cond) { int d = (sbyte)Fetch8(); if (cond) PC = (PC + d) & 0xFFFF; }

    void Rmw(string mn, AM m)
    {
        bool b8 = M8; int mask = b8 ? 0xFF : 0xFFFF, hb = b8 ? 0x80 : 0x8000;
        int a = 0, v;
        if (m == AM.Acc) v = A & mask; else { a = Addr(m); v = b8 ? Read(a) : Read16(a); }
        switch (mn)
        {
            case "INC": v = (v + 1) & mask; break;
            case "DEC": v = (v - 1) & mask; break;
            case "ASL": P = (v & hb) != 0 ? P | FC : P & ~FC; v = (v << 1) & mask; break;
            case "LSR": P = (v & 1) != 0 ? P | FC : P & ~FC; v >>= 1; break;
            case "ROL": { int c = P & FC; P = (v & hb) != 0 ? P | FC : P & ~FC; v = ((v << 1) | c) & mask; break; }
            case "ROR": { int c = P & FC; P = (v & 1) != 0 ? P | FC : P & ~FC; v = (v >> 1) | (c != 0 ? hb : 0); break; }
        }
        NZ(v, b8);
        if (m == AM.Acc) SetA(v); else Store(a, v, b8);
    }

    public void Reset()
    {
        E = true; P = FM | FX | FI; S = 0x01FF; D = 0; DB = 0; PB = 0; A = X = Y = 0;
        PC = Read16(0xFFFC);
    }

    public void Nmi()
    {
        Waiting = false;
        if (!E) Push8(PB);
        Push16(PC); Push8(P);
        P |= FI; P &= ~FD;
        PB = 0; PC = Read16(E ? 0xFFFA : 0xFFEA);
        NmiDepth++; DmaBytesNmi = 0; NmiInstr = 0;
    }

    public void Step()
    {
        int op = Fetch8();
        string mn = Ops.MnOf[op];
        AM m = Ops.ModeOf[op];
        Instr++;
        if (NmiDepth > 0) NmiInstr++;
        int t, v;
        switch (mn)
        {
            case "LDA": v = LoadM(m); SetA(v); NZ(v, M8); break;
            case "LDX": v = LoadX(m); X = v; NZ(v, X8); break;
            case "LDY": v = LoadX(m); Y = v; NZ(v, X8); break;
            case "STA": Store(Addr(m), A, M8); break;
            case "STX": Store(Addr(m), X, X8); break;
            case "STY": Store(Addr(m), Y, X8); break;
            case "STZ": Store(Addr(m), 0, M8); break;
            case "ADC": Adc(LoadM(m)); break;
            case "SBC": Adc(~LoadM(m) & (M8 ? 0xFF : 0xFFFF)); break;
            case "AND": v = Acc & LoadM(m); SetA(v); NZ(v, M8); break;
            case "ORA": v = Acc | LoadM(m); SetA(v); NZ(v, M8); break;
            case "EOR": v = Acc ^ LoadM(m); SetA(v); NZ(v, M8); break;
            case "CMP": v = LoadM(m); Cmp(Acc, v, M8); break;
            case "CPX": v = LoadX(m); Cmp(X, v, X8); break;
            case "CPY": v = LoadX(m); Cmp(Y, v, X8); break;
            case "BIT":
                {
                    v = LoadM(m);
                    if ((Acc & v) == 0) P |= FZ; else P &= ~FZ;
                    if (m != AM.Imm)
                    {
                        int hb = M8 ? 0x80 : 0x8000;
                        P = (v & hb) != 0 ? P | FN : P & ~FN;
                        P = (v & (hb >> 1)) != 0 ? P | FV : P & ~FV;
                    }
                    break;
                }
            case "INC": case "DEC": case "ASL": case "LSR": case "ROL": case "ROR": Rmw(mn, m); break;
            case "TSB": case "TRB":
                {
                    int a = Addr(m); v = M8 ? Read(a) : Read16(a);
                    if ((Acc & v) == 0) P |= FZ; else P &= ~FZ;
                    v = mn == "TSB" ? (v | Acc) : (v & ~Acc);
                    Store(a, v, M8); break;
                }
            case "INX": X = (X + 1) & (X8 ? 0xFF : 0xFFFF); NZ(X, X8); break;
            case "DEX": X = (X - 1) & (X8 ? 0xFF : 0xFFFF); NZ(X, X8); break;
            case "INY": Y = (Y + 1) & (X8 ? 0xFF : 0xFFFF); NZ(Y, X8); break;
            case "DEY": Y = (Y - 1) & (X8 ? 0xFF : 0xFFFF); NZ(Y, X8); break;
            case "BPL": Branch((P & FN) == 0); break;
            case "BMI": Branch((P & FN) != 0); break;
            case "BVC": Branch((P & FV) == 0); break;
            case "BVS": Branch((P & FV) != 0); break;
            case "BCC": Branch((P & FC) == 0); break;
            case "BCS": Branch((P & FC) != 0); break;
            case "BNE": Branch((P & FZ) == 0); break;
            case "BEQ": Branch((P & FZ) != 0); break;
            case "BRA": Branch(true); break;
            case "BRL": t = (short)Fetch16(); PC = (PC + t) & 0xFFFF; break;
            case "JMP":
                switch (m)
                {
                    case AM.Abs: PC = Fetch16(); break;
                    case AM.Long: t = Fetch24(); PB = t >> 16; PC = t & 0xFFFF; break;
                    case AM.AbsInd: PC = Read16(Fetch16()); break;
                    case AM.AbsIndX: t = Fetch16(); PC = Read16((PB << 16) | ((t + X) & 0xFFFF)); break;
                    case AM.AbsIndL: t = Read24(Fetch16()); PB = t >> 16; PC = t & 0xFFFF; break;
                }
                break;
            case "JSR":
                if (m == AM.Abs) { t = Fetch16(); Push16((PC - 1) & 0xFFFF); PC = t; }
                else { t = Fetch16(); Push16((PC - 1) & 0xFFFF); PC = Read16((PB << 16) | ((t + X) & 0xFFFF)); }
                break;
            case "JSL": t = Fetch24(); Push8(PB); Push16((PC - 1) & 0xFFFF); PB = t >> 16; PC = t & 0xFFFF; break;
            case "RTS": PC = (Pull16() + 1) & 0xFFFF; break;
            case "RTL": PC = (Pull16() + 1) & 0xFFFF; PB = Pull8(); break;
            case "RTI":
                P = Pull8(); ApplyFlags(); PC = Pull16(); if (!E) PB = Pull8();
                if (NmiDepth > 0)
                {
                    NmiDepth--;
                    if (DmaBytesNmi > MaxDmaBytesNmi) MaxDmaBytesNmi = DmaBytesNmi;
                    if (NmiInstr > MaxNmiInstr) MaxNmiInstr = NmiInstr;
                }
                break;
            case "CLC": P &= ~FC; break;
            case "SEC": P |= FC; break;
            case "CLI": P &= ~FI; break;
            case "SEI": P |= FI; break;
            case "CLV": P &= ~FV; break;
            case "CLD": P &= ~FD; break;
            case "SED": P |= FD; break;
            case "REP": P &= ~Fetch8(); ApplyFlags(); break;
            case "SEP": P |= Fetch8(); ApplyFlags(); break;
            case "XCE":
                {
                    bool c = (P & FC) != 0;
                    if (E) P |= FC; else P &= ~FC;
                    E = c;
                    if (E) { P |= FM | FX; S = 0x100 | (S & 0xFF); }
                    ApplyFlags(); break;
                }
            case "TAX": X = X8 ? (A & 0xFF) : A; NZ(X, X8); break;
            case "TAY": Y = X8 ? (A & 0xFF) : A; NZ(Y, X8); break;
            case "TXA": if (M8) A = (A & 0xFF00) | (X & 0xFF); else A = X; NZ(Acc, M8); break;
            case "TYA": if (M8) A = (A & 0xFF00) | (Y & 0xFF); else A = Y; NZ(Acc, M8); break;
            case "TXY": Y = X; NZ(Y, X8); break;
            case "TYX": X = Y; NZ(X, X8); break;
            case "TCD": D = A; NZ(D, false); break;
            case "TDC": A = D; NZ(A, false); break;
            case "TCS": S = E ? (0x100 | (A & 0xFF)) : A; break;
            case "TSC": A = S; NZ(A, false); break;
            case "TXS": S = E ? (0x100 | (X & 0xFF)) : X; break;
            case "TSX": X = X8 ? (S & 0xFF) : S; NZ(X, X8); break;
            case "XBA": A = ((A >> 8) | (A << 8)) & 0xFFFF; NZ(A & 0xFF, true); break;
            case "PHA": if (M8) Push8(A & 0xFF); else Push16(A); break;
            case "PLA": v = M8 ? Pull8() : Pull16(); SetA(v); NZ(v, M8); break;
            case "PHX": if (X8) Push8(X); else Push16(X); break;
            case "PLX": X = X8 ? Pull8() : Pull16(); NZ(X, X8); break;
            case "PHY": if (X8) Push8(Y); else Push16(Y); break;
            case "PLY": Y = X8 ? Pull8() : Pull16(); NZ(Y, X8); break;
            case "PHP": Push8(P); break;
            case "PLP": P = Pull8(); ApplyFlags(); break;
            case "PHB": Push8(DB); break;
            case "PLB": DB = Pull8(); NZ(DB, true); break;
            case "PHD": Push16(D); break;
            case "PLD": D = Pull16(); NZ(D, false); break;
            case "PHK": Push8(PB); break;
            case "PEA": Push16(Fetch16()); break;
            case "NOP": break;
            case "WAI": Waiting = true; break;
            default:
                throw new Exception("unhandled opcode " + op.ToString("X2") + " (" + (mn ?? "?") + ") at " + PB.ToString("X2") + ":" + ((PC - 1) & 0xFFFF).ToString("X4"));
        }
    }

    // runs one video frame: vblank NMI, then CPU until WAI. returns instructions executed
    public long RunFrame()
    {
        NmiFlag = true;
        if ((Nmitimen & 0x80) != 0) Nmi();
        else if (Waiting) throw new Exception("WAI with NMI disabled: CPU would hang");
        long start = Instr;
        while (!Waiting)
        {
            Step();
            if (Instr - start > 2000000) throw new Exception("frame never finished (hang) at " + Loc());
        }
        Apu.Run(3000);
        return Instr - start;
    }

    // ------------------------------------------------ rendering
    int TilePixel(int charBase, int tile, int bpp, int px, int py)
    {
        int ta = charBase + tile * bpp * 4, idx = 0, bit = 7 - px;
        for (int k = 0; k < bpp / 2; k++)
        {
            int w = Vram[(ta + k * 8 + py) & 0x7FFF];
            idx |= ((w >> bit) & 1) << (2 * k);
            idx |= ((w >> (8 + bit)) & 1) << (2 * k + 1);
        }
        return idx;
    }

    int BgPixel(int bg, int bpp, int sx, int sy, out int prio)
    {
        prio = 0;
        int sc = Bgsc[bg], mapBase = (sc >> 2) << 10;
        bool w64 = (sc & 1) != 0, h64 = (sc & 2) != 0;
        int nba = bg < 2 ? Bg12nba : Bg34nba;
        int charBase = (((bg & 1) == 0) ? (nba & 0xF) : (nba >> 4)) << 12;
        int bx = (sx + Hofs[bg]) & (w64 ? 511 : 255);
        int by = (sy + 1 + Vofs[bg]) & (h64 ? 511 : 255);
        int tx = bx >> 3, ty = by >> 3;
        int addr = mapBase + ((ty & 31) << 5) + (tx & 31);
        if (tx >= 32) addr += 0x400;
        if (ty >= 32) addr += w64 ? 0x800 : 0x400;
        int e = Vram[addr & 0x7FFF];
        int tile = e & 0x3FF, pal = (e >> 10) & 7;
        prio = (e >> 13) & 1;
        int px = bx & 7, py = by & 7;
        if ((e & 0x4000) != 0) px = 7 - px;
        if ((e & 0x8000) != 0) py = 7 - py;
        int idx = TilePixel(charBase, tile, bpp, px, py);
        if (idx == 0) return -1;
        return bpp == 4 ? pal * 16 + idx : pal * 4 + idx;
    }

    public Bitmap Render(int scale)
    {
        int[] sprCol = new int[256 * 224], sprPrio = new int[256 * 224];
        for (int i = 0; i < sprCol.Length; i++) sprCol[i] = -1;
        int obBase = (Obsel & 7) << 13;
        int nameGap = (((Obsel >> 3) & 3) + 1) << 12;
        int[] small = { 8, 8, 8, 16, 16, 32 }, large = { 16, 32, 64, 32, 64, 64 };
        int sz = (Obsel >> 5) & 7; if (sz > 5) sz = 0;
        for (int i = 127; i >= 0; i--)
        {
            int x = Oam[i * 4], y = Oam[i * 4 + 1], t = Oam[i * 4 + 2], at = Oam[i * 4 + 3];
            int hi = Oam[512 + i / 4] >> ((i & 3) * 2);
            x |= (hi & 1) << 8; if (x >= 256) x -= 512;
            int size = (hi & 2) != 0 ? large[sz] : small[sz];
            int pal = (at >> 1) & 7, prio = (at >> 4) & 3;
            for (int cy = 0; cy < size; cy++)
            {
                int row = (y + cy) & 0xFF;
                if (row >= 224) continue;
                for (int cx = 0; cx < size; cx++)
                {
                    int col = x + cx;
                    if (col < 0 || col >= 256) continue;
                    int fx = (at & 0x40) != 0 ? size - 1 - cx : cx;
                    int fy = (at & 0x80) != 0 ? size - 1 - cy : cy;
                    int tn = (((t & 0xF0) + ((fy >> 3) << 4)) & 0xF0) | ((t + (fx >> 3)) & 0x0F);
                    int cb = obBase + ((at & 1) != 0 ? nameGap : 0);
                    int idx = TilePixel(cb, tn, 4, fx & 7, fy & 7);
                    if (idx == 0) continue;
                    sprCol[row * 256 + col] = 128 + pal * 16 + idx;
                    sprPrio[row * 256 + col] = prio | (pal >= 4 ? 4 : 0);
                }
            }
        }
        var bmp = new Bitmap(256 * scale, 224 * scale, PixelFormat.Format24bppRgb);
        bool forced = (Inidisp & 0x80) != 0;
        int bright = Inidisp & 15;
        bool bg3top = (Bgmode & 8) != 0;
        for (int y = 0; y < 224; y++)
            for (int x = 0; x < 256; x++)
            {
                int bestZ = 0, color = 0, layer = 5;
                int p1v = 0, p2v = 0, p3v = 0;
                int c1 = (Tm & 1) != 0 ? BgPixel(0, 4, x, y, out p1v) : -1;
                int c2 = (Tm & 2) != 0 ? BgPixel(1, 4, x, y, out p2v) : -1;
                int c3 = (Tm & 4) != 0 ? BgPixel(2, 2, x, y, out p3v) : -1;
                int sc = (Tm & 16) != 0 ? sprCol[y * 256 + x] : -1;
                int sp = sprPrio[y * 256 + x] & 3;
                // mode 1 priority (front to back): BG3h*, S3, BG1h, BG2h, S2, BG1l, BG2l, S1, BG3h, S0, BG3l
                Action<int, int, int> cand = (z, c, l) => { if (c >= 0 && z > bestZ) { bestZ = z; color = c; layer = l; } };
                cand(p1v == 1 ? 9 : 6, c1, 0);
                cand(p2v == 1 ? 8 : 5, c2, 1);
                cand(p3v == 1 ? (bg3top ? 11 : 3) : 1, c3, 2);
                if (sc >= 0) cand(new[] { 2, 4, 7, 10 }[sp], sc, 4);
                int rgb = Cgram[color];
                int r = rgb & 31, g = (rgb >> 5) & 31, b = (rgb >> 10) & 31;
                bool math = (Cgadsub & (1 << layer)) != 0;
                if (layer == 4 && (sprPrio[y * 256 + x] & 4) == 0) math = false;
                if (math && (Cgadsub & 0x80) == 0) { r = Math.Min(31, r + ColR); g = Math.Min(31, g + ColG); b = Math.Min(31, b + ColB); }
                if (forced) { r = g = b = 0; }
                else { r = r * bright / 15; g = g * bright / 15; b = b * bright / 15; }
                Color col = Color.FromArgb(r * 255 / 31, g * 255 / 31, b * 255 / 31);
                for (int dy = 0; dy < scale; dy++) for (int dx = 0; dx < scale; dx++) bmp.SetPixel(x * scale + dx, y * scale + dy, col);
            }
        return bmp;
    }
}
