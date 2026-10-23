using System;
using System.Collections.Generic;

// 65816 addressing modes
public enum AM { Imp, Acc, Imm, Dp, DpX, DpY, Abs, AbsX, AbsY, Long, LongX, DpInd, DpIndX, DpIndY, DpIndL, DpIndLY, AbsInd, AbsIndX, AbsIndL, Rel, RelL, Sr, SrIndY }

// Opcode table shared by the assembler and the test emulator
public static class Ops
{
    public static readonly Dictionary<string, Dictionary<AM, int>> ByName = new Dictionary<string, Dictionary<AM, int>>();
    public static readonly string[] MnOf = new string[256];
    public static readonly AM[] ModeOf = new AM[256];
    public static readonly HashSet<string> ImmA = new HashSet<string> { "ORA", "AND", "EOR", "ADC", "LDA", "CMP", "SBC", "BIT" };
    public static readonly HashSet<string> ImmX = new HashSet<string> { "LDX", "LDY", "CPX", "CPY" };

    static void Add(string mn, AM m, int op)
    {
        if (MnOf[op] != null) throw new Exception("duplicate opcode " + op.ToString("X2") + " " + mn + " vs " + MnOf[op]);
        MnOf[op] = mn; ModeOf[op] = m;
        Alias(mn, m, op);
    }

    static void Alias(string mn, AM m, int op)
    {
        Dictionary<AM, int> d;
        if (!ByName.TryGetValue(mn, out d)) { d = new Dictionary<AM, int>(); ByName[mn] = d; }
        d[m] = op;
    }

    public static int OperandSize(AM m, bool immWide)
    {
        switch (m)
        {
            case AM.Imp: case AM.Acc: return 0;
            case AM.Imm: return immWide ? 2 : 1;
            case AM.Abs: case AM.AbsX: case AM.AbsY: case AM.AbsInd: case AM.AbsIndX: case AM.AbsIndL: case AM.RelL: return 2;
            case AM.Long: case AM.LongX: return 3;
            default: return 1;
        }
    }

    static Ops()
    {
        string[] g1 = { "ORA", "AND", "EOR", "ADC", "STA", "LDA", "CMP", "SBC" };
        for (int i = 0; i < 8; i++)
        {
            string mn = g1[i]; int b = i * 0x20 + 1;
            if (mn != "STA") Add(mn, AM.Imm, b + 8);
            Add(mn, AM.DpIndX, b); Add(mn, AM.Sr, b + 2); Add(mn, AM.Dp, b + 4); Add(mn, AM.DpIndL, b + 6);
            Add(mn, AM.Abs, b + 0xC); Add(mn, AM.Long, b + 0xE); Add(mn, AM.DpIndY, b + 0x10); Add(mn, AM.DpInd, b + 0x11);
            Add(mn, AM.SrIndY, b + 0x12); Add(mn, AM.DpX, b + 0x14); Add(mn, AM.DpIndLY, b + 0x16); Add(mn, AM.AbsY, b + 0x18);
            Add(mn, AM.AbsX, b + 0x1C); Add(mn, AM.LongX, b + 0x1E);
        }
        string[] sh = { "ASL", "ROL", "LSR", "ROR" };
        for (int i = 0; i < 4; i++)
        {
            int b = i * 0x20; string mn = sh[i];
            Add(mn, AM.Dp, b + 6); Add(mn, AM.Acc, b + 0xA); Add(mn, AM.Abs, b + 0xE); Add(mn, AM.DpX, b + 0x16); Add(mn, AM.AbsX, b + 0x1E);
        }
        Add("INC", AM.Acc, 0x1A); Add("INC", AM.Dp, 0xE6); Add("INC", AM.Abs, 0xEE); Add("INC", AM.DpX, 0xF6); Add("INC", AM.AbsX, 0xFE);
        Add("DEC", AM.Acc, 0x3A); Add("DEC", AM.Dp, 0xC6); Add("DEC", AM.Abs, 0xCE); Add("DEC", AM.DpX, 0xD6); Add("DEC", AM.AbsX, 0xDE);
        Add("BIT", AM.Imm, 0x89); Add("BIT", AM.Dp, 0x24); Add("BIT", AM.Abs, 0x2C); Add("BIT", AM.DpX, 0x34); Add("BIT", AM.AbsX, 0x3C);
        Add("CPX", AM.Imm, 0xE0); Add("CPX", AM.Dp, 0xE4); Add("CPX", AM.Abs, 0xEC);
        Add("CPY", AM.Imm, 0xC0); Add("CPY", AM.Dp, 0xC4); Add("CPY", AM.Abs, 0xCC);
        Add("LDX", AM.Imm, 0xA2); Add("LDX", AM.Dp, 0xA6); Add("LDX", AM.Abs, 0xAE); Add("LDX", AM.DpY, 0xB6); Add("LDX", AM.AbsY, 0xBE);
        Add("LDY", AM.Imm, 0xA0); Add("LDY", AM.Dp, 0xA4); Add("LDY", AM.Abs, 0xAC); Add("LDY", AM.DpX, 0xB4); Add("LDY", AM.AbsX, 0xBC);
        Add("STX", AM.Dp, 0x86); Add("STX", AM.Abs, 0x8E); Add("STX", AM.DpY, 0x96);
        Add("STY", AM.Dp, 0x84); Add("STY", AM.Abs, 0x8C); Add("STY", AM.DpX, 0x94);
        Add("STZ", AM.Dp, 0x64); Add("STZ", AM.DpX, 0x74); Add("STZ", AM.Abs, 0x9C); Add("STZ", AM.AbsX, 0x9E);
        Add("TSB", AM.Dp, 0x04); Add("TSB", AM.Abs, 0x0C); Add("TRB", AM.Dp, 0x14); Add("TRB", AM.Abs, 0x1C);
        Add("JMP", AM.Abs, 0x4C); Add("JMP", AM.Long, 0x5C); Add("JMP", AM.AbsInd, 0x6C); Add("JMP", AM.AbsIndX, 0x7C); Add("JMP", AM.AbsIndL, 0xDC);
        Alias("JML", AM.Long, 0x5C); Alias("JML", AM.AbsIndL, 0xDC);
        Add("JSR", AM.Abs, 0x20); Add("JSR", AM.AbsIndX, 0xFC); Add("JSL", AM.Long, 0x22);
        string[] br = { "BPL", "BMI", "BVC", "BVS", "BCC", "BCS", "BNE", "BEQ" };
        for (int i = 0; i < 8; i++) Add(br[i], AM.Rel, 0x10 + i * 0x20);
        Add("BRA", AM.Rel, 0x80); Add("BRL", AM.RelL, 0x82);
        Add("REP", AM.Imm, 0xC2); Add("SEP", AM.Imm, 0xE2);
        Add("BRK", AM.Imm, 0x00); Add("COP", AM.Imm, 0x02); Add("WDM", AM.Imm, 0x42);
        Add("PEA", AM.Abs, 0xF4);
        var imp = new Dictionary<string, int> {
            {"CLC",0x18},{"SEC",0x38},{"CLI",0x58},{"SEI",0x78},{"CLV",0xB8},{"CLD",0xD8},{"SED",0xF8},
            {"DEX",0xCA},{"DEY",0x88},{"INX",0xE8},{"INY",0xC8},{"NOP",0xEA},
            {"PHA",0x48},{"PHB",0x8B},{"PHD",0x0B},{"PHK",0x4B},{"PHP",0x08},{"PHX",0xDA},{"PHY",0x5A},
            {"PLA",0x68},{"PLB",0xAB},{"PLD",0x2B},{"PLP",0x28},{"PLX",0xFA},{"PLY",0x7A},
            {"RTI",0x40},{"RTL",0x6B},{"RTS",0x60},{"STP",0xDB},
            {"TAX",0xAA},{"TAY",0xA8},{"TCD",0x5B},{"TCS",0x1B},{"TDC",0x7B},{"TSC",0x3B},{"TSX",0xBA},
            {"TXA",0x8A},{"TXS",0x9A},{"TXY",0x9B},{"TYA",0x98},{"TYX",0xBB},{"WAI",0xCB},{"XBA",0xEB},{"XCE",0xFB}
        };
        foreach (var kv in imp) Add(kv.Key, AM.Imp, kv.Value);
    }
}
