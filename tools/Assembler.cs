using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

// Small two-pass 65816 assembler (LoROM, 32KB banks starting at $8000)
public class Assembler
{
    public const string Glyphs = " 0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ!-.@<>[]";
    public Dictionary<string, long> Sym = new Dictionary<string, long>();
    public List<string> Errors = new List<string>();
    public byte[] Rom;
    public int[] BankUse = new int[64];
    Dictionary<string, byte[]> blobs;
    int bank, off, pass;
    bool a16, x16;
    string global = "";
    List<AM> modeLog = new List<AM>();
    int modeIdx;

    public Assembler(int romSize, Dictionary<string, byte[]> blobs) { Rom = new byte[romSize]; this.blobs = blobs; }

    long Pc { get { return ((long)bank << 16) | (0x8000L + off); } }

    public bool Assemble(string[] lines)
    {
        for (pass = 1; pass <= 2; pass++)
        {
            bank = 0; off = 0; a16 = false; x16 = false; global = ""; modeIdx = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                try { Line(lines[i]); }
                catch (Exception e)
                {
                    Errors.Add("line " + (i + 1) + ": " + e.Message + "   >> " + lines[i].Trim());
                    if (Errors.Count > 30) return false;
                }
            }
            if (Errors.Count > 0) return false;
        }
        return true;
    }

    void Emit(int b)
    {
        if (off >= 0x8000) throw new Exception("bank " + bank + " overflow");
        if (pass == 2)
        {
            int fo = bank * 0x8000 + off;
            if (fo >= Rom.Length) throw new Exception("ROM overflow");
            Rom[fo] = (byte)b;
        }
        off++;
        if (off > BankUse[bank]) BankUse[bank] = off;
    }

    void EmitN(long v, int n) { for (int i = 0; i < n; i++) Emit((int)((v >> (8 * i)) & 0xFF)); }

    static string StripComment(string s)
    {
        bool q = false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '"') q = !q;
            else if (c == ';' && !q) return s.Substring(0, i);
        }
        return s;
    }

    static readonly Regex reLabel = new Regex(@"^([@A-Za-z_][\w@]*):(.*)$");
    static readonly Regex reConst = new Regex(@"^([A-Za-z_]\w*)\s*=\s*(.+)$");

    string Full(string name) { return name.StartsWith("@") ? global + name : name; }

    void Define(string name, long v)
    {
        if (pass == 1)
        {
            if (Sym.ContainsKey(name)) throw new Exception("duplicate symbol " + name);
            Sym[name] = v;
        }
        else
        {
            long old;
            if (!Sym.TryGetValue(name, out old) || old != v) throw new Exception("phase error on " + name);
        }
    }

    void Line(string raw)
    {
        string s = StripComment(raw).Trim();
        if (s.Length == 0) return;
        Match m = reLabel.Match(s);
        if (m.Success)
        {
            string name = m.Groups[1].Value;
            if (!name.StartsWith("@")) global = name;
            Define(Full(name), Pc);
            s = m.Groups[2].Value.Trim();
            if (s.Length == 0) return;
        }
        m = reConst.Match(s);
        if (m.Success)
        {
            long? v = Eval(m.Groups[2].Value);
            if (v == null) throw new Exception("constant must be defined from known values");
            Define(m.Groups[1].Value, v.Value);
            return;
        }
        if (s[0] == '.') { Directive(s); return; }
        Instruction(s);
    }

    long Need(string e)
    {
        long? v = Eval(e);
        if (v == null) throw new Exception("value must be known: " + e);
        return v.Value;
    }

    long EvalData(string e)
    {
        long? v = Eval(e);
        if (v == null) { if (pass == 2) throw new Exception("undefined symbol in " + e); return 0; }
        return v.Value;
    }

    static List<string> SplitArgs(string s)
    {
        var res = new List<string>();
        var sb = new StringBuilder();
        bool q = false; int depth = 0;
        foreach (char c in s)
        {
            if (c == '"') q = !q;
            if (!q && c == '(') depth++;
            if (!q && c == ')') depth--;
            if (c == ',' && !q && depth == 0) { res.Add(sb.ToString().Trim()); sb.Clear(); }
            else sb.Append(c);
        }
        if (sb.ToString().Trim().Length > 0) res.Add(sb.ToString().Trim());
        return res;
    }

    static string Unquote(string s)
    {
        s = s.Trim();
        if (s.Length < 2 || s[0] != '"' || s[s.Length - 1] != '"') throw new Exception("expected quoted string");
        return s.Substring(1, s.Length - 2);
    }

    void Directive(string s)
    {
        int sp = s.IndexOfAny(new[] { ' ', '\t' });
        string d = (sp < 0 ? s : s.Substring(0, sp)).ToLowerInvariant();
        string rest = sp < 0 ? "" : s.Substring(sp + 1).Trim();
        switch (d)
        {
            case ".bank": bank = (int)Need(rest); off = 0; break;
            case ".org":
                {
                    long a = Need(rest) & 0xFFFF;
                    if (a < 0x8000) throw new Exception(".org must be >= $8000");
                    int no = (int)(a - 0x8000);
                    if (no < off) throw new Exception(".org moves backwards (code too large?)");
                    while (off < no) Emit(0);
                    break;
                }
            case ".a8": a16 = false; break;
            case ".a16": a16 = true; break;
            case ".i8": x16 = false; break;
            case ".i16": x16 = true; break;
            case ".db":
                foreach (string item in SplitArgs(rest))
                {
                    if (item.StartsWith("\"")) { foreach (char c in Unquote(item)) Emit(c); continue; }
                    long v = EvalData(item);
                    if (v < -128 || v > 255) throw new Exception(".db value out of range: " + item);
                    Emit((int)(v & 0xFF));
                }
                break;
            case ".dw":
                foreach (string item in SplitArgs(rest))
                {
                    long v = EvalData(item);
                    if (v < -32768 || v > 0xFFFF) throw new Exception(".dw value out of range: " + item);
                    EmitN(v & 0xFFFF, 2);
                }
                break;
            case ".dl":
                foreach (string item in SplitArgs(rest))
                {
                    long v = EvalData(item);
                    if (v < 0 || v > 0xFFFFFF) throw new Exception(".dl value out of range: " + item);
                    EmitN(v, 3);
                }
                break;
            case ".str":
                foreach (char c in Unquote(rest))
                {
                    int g = Glyphs.IndexOf(c);
                    if (g < 0) throw new Exception("character not in font: " + c);
                    Emit(g);
                }
                Emit(0xFF);
                break;
            case ".blob":
                {
                    byte[] b;
                    if (!blobs.TryGetValue(rest, out b)) throw new Exception("unknown blob " + rest);
                    foreach (byte x in b) Emit(x);
                    break;
                }
            default: throw new Exception("unknown directive " + d);
        }
    }

    void Instruction(string s)
    {
        int sp = s.IndexOfAny(new[] { ' ', '\t' });
        string mnFull = sp < 0 ? s : s.Substring(0, sp);
        string opnd = sp < 0 ? "" : s.Substring(sp + 1).Trim();
        string mn = mnFull.ToUpperInvariant();
        string suffix = "";
        int dot = mn.IndexOf('.');
        if (dot >= 0) { suffix = mn.Substring(dot + 1); mn = mn.Substring(0, dot); }
        Dictionary<AM, int> modes;
        if (!Ops.ByName.TryGetValue(mn, out modes)) throw new Exception("unknown mnemonic " + mn);

        AM mode; string expr = null;
        string lo = opnd.ToLowerInvariant();
        bool isBranch = modes.ContainsKey(AM.Rel) || modes.ContainsKey(AM.RelL);
        if (isBranch) { mode = modes.ContainsKey(AM.Rel) ? AM.Rel : AM.RelL; expr = opnd; }
        else if (opnd == "") mode = modes.ContainsKey(AM.Imp) ? AM.Imp : AM.Acc;
        else if (lo == "a") mode = AM.Acc;
        else if (opnd[0] == '#') { mode = AM.Imm; expr = opnd.Substring(1); }
        else if (opnd[0] == '[')
        {
            if (lo.EndsWith("],y")) { mode = AM.DpIndLY; expr = opnd.Substring(1, opnd.Length - 4); }
            else if (lo.EndsWith("]")) { expr = opnd.Substring(1, opnd.Length - 2); mode = modes.ContainsKey(AM.AbsIndL) ? AM.AbsIndL : AM.DpIndL; }
            else throw new Exception("bad operand");
        }
        else if (opnd[0] == '(')
        {
            if (lo.EndsWith("),y"))
            {
                string inner = opnd.Substring(1, opnd.Length - 4);
                if (inner.ToLowerInvariant().EndsWith(",s")) { mode = AM.SrIndY; expr = inner.Substring(0, inner.Length - 2); }
                else { mode = AM.DpIndY; expr = inner; }
            }
            else if (lo.EndsWith(",x)")) { expr = opnd.Substring(1, opnd.Length - 4); mode = modes.ContainsKey(AM.AbsIndX) ? AM.AbsIndX : AM.DpIndX; }
            else if (lo.EndsWith(")")) { expr = opnd.Substring(1, opnd.Length - 2); mode = modes.ContainsKey(AM.AbsInd) ? AM.AbsInd : AM.DpInd; }
            else throw new Exception("bad operand");
        }
        else
        {
            int idx = 0;
            expr = opnd;
            if (lo.EndsWith(",x")) { idx = 1; expr = opnd.Substring(0, opnd.Length - 2); }
            else if (lo.EndsWith(",y")) { idx = 2; expr = opnd.Substring(0, opnd.Length - 2); }
            else if (lo.EndsWith(",s")) { idx = 3; expr = opnd.Substring(0, opnd.Length - 2); }
            if (idx == 3) mode = AM.Sr;
            else mode = ChooseSize(modes, idx, suffix, expr);
        }
        if (!modes.ContainsKey(mode)) throw new Exception("addressing mode " + mode + " not valid for " + mn);
        int opc = modes[mode];
        bool immWide = false;
        if (mode == AM.Imm) immWide = Ops.ImmA.Contains(mn) ? a16 : (Ops.ImmX.Contains(mn) ? x16 : false);
        int size = Ops.OperandSize(mode, immWide);
        long v = 0;
        if (expr != null)
        {
            long? ev = Eval(expr);
            if (ev == null) { if (pass == 2) throw new Exception("undefined symbol in " + expr); }
            else v = ev.Value;
        }
        Emit(opc);
        if (mode == AM.Rel || mode == AM.RelL)
        {
            long d = v - (Pc + size);
            if (pass == 2)
            {
                if (mode == AM.Rel && (d < -128 || d > 127)) throw new Exception("branch out of range (" + d + ")");
                if ((v >> 16) != bank) throw new Exception("branch to other bank");
            }
            EmitN(d, size);
        }
        else
        {
            if (pass == 2) CheckFit(mn, mode, v, size);
            EmitN(v, size);
        }
        if (mn == "REP" || mn == "SEP")
        {
            bool set = mn == "SEP";
            if ((v & 0x20) != 0) a16 = !set;
            if ((v & 0x10) != 0) x16 = !set;
        }
    }

    AM ChooseSize(Dictionary<AM, int> modes, int idx, string suffix, string expr)
    {
        if (pass == 2) return modeLog[modeIdx++];
        int pref;
        if (suffix == "B") pref = 1;
        else if (suffix == "W") pref = 2;
        else if (suffix == "L") pref = 3;
        else
        {
            long? v = Eval(expr);
            if (v != null && v.Value >= 0 && v.Value < 0x100) pref = 1;
            else if (v == null || v.Value <= 0xFFFF) pref = 2;
            else pref = 3;
        }
        AM[] dp = { AM.Dp, AM.DpX, AM.DpY }, ab = { AM.Abs, AM.AbsX, AM.AbsY }, lg = { AM.Long, AM.LongX, AM.Imp };
        AM result = AM.Imp; bool found = false;
        for (int p = pref; p <= 3 && !found; p++)
        {
            AM cand = p == 1 ? dp[idx] : (p == 2 ? ab[idx] : lg[idx]);
            if (cand != AM.Imp && modes.ContainsKey(cand)) { result = cand; found = true; }
            if (suffix != "") break;
        }
        if (!found) throw new Exception("no suitable addressing mode");
        modeLog.Add(result); modeIdx++;
        return result;
    }

    void CheckFit(string mn, AM mode, long v, int size)
    {
        if (mode == AM.Imm)
        {
            long max = size == 1 ? 0xFF : 0xFFFF, min = size == 1 ? -0x80 : -0x8000;
            if (v > max || v < min) throw new Exception("immediate $" + v.ToString("X") + " does not fit in " + size + " byte(s) - check .a8/.a16");
        }
        else if (size == 1)
        {
            if (v < 0 || v > 0xFF) throw new Exception("direct page operand out of range: $" + v.ToString("X"));
        }
        else if (size == 2)
        {
            long b = v >> 16;
            if (mn == "JMP" || mn == "JSR") { if (b != bank) throw new Exception("jump target in other bank"); }
            else if (b != 0) throw new Exception("absolute operand outside bank 0 ($" + v.ToString("X") + ")");
        }
    }

    // ---------------- expressions ----------------
    string es; int ep;

    long? Eval(string s)
    {
        string saveS = es; int saveP = ep;
        es = s; ep = 0;
        long? v = POr();
        Ws();
        if (ep < es.Length) throw new Exception("bad expression: " + s);
        es = saveS; ep = saveP;
        return v;
    }

    void Ws() { while (ep < es.Length && char.IsWhiteSpace(es[ep])) ep++; }

    bool Take(string t)
    {
        Ws();
        if (ep + t.Length <= es.Length && string.CompareOrdinal(es, ep, t, 0, t.Length) == 0) { ep += t.Length; return true; }
        return false;
    }

    static long? Bin(long? a, long? b, Func<long, long, long> f) { if (a == null || b == null) return null; return f(a.Value, b.Value); }

    long? POr() { long? l = PAnd(); while (Take("|")) { long? r = PAnd(); l = Bin(l, r, (x, y) => x | y); } return l; }
    long? PAnd() { long? l = PShift(); while (Take("&")) { long? r = PShift(); l = Bin(l, r, (x, y) => x & y); } return l; }
    long? PShift()
    {
        long? l = PAdd();
        while (true)
        {
            if (Take("<<")) { long? r = PAdd(); l = Bin(l, r, (x, y) => x << (int)y); }
            else if (Take(">>")) { long? r = PAdd(); l = Bin(l, r, (x, y) => x >> (int)y); }
            else return l;
        }
    }
    long? PAdd()
    {
        long? l = PMul();
        while (true)
        {
            if (Take("+")) { long? r = PMul(); l = Bin(l, r, (x, y) => x + y); }
            else if (Take("-")) { long? r = PMul(); l = Bin(l, r, (x, y) => x - y); }
            else return l;
        }
    }
    long? PMul()
    {
        long? l = PUnary();
        while (true)
        {
            if (Take("*")) { long? r = PUnary(); l = Bin(l, r, (x, y) => x * y); }
            else if (Take("/")) { long? r = PUnary(); l = Bin(l, r, (x, y) => x / y); }
            else return l;
        }
    }
    long? PUnary()
    {
        Ws();
        if (Take("-")) { long? v = PUnary(); return v == null ? null : -v; }
        if (Take("~")) { long? v = PUnary(); return v == null ? null : ~v; }
        if (ep < es.Length && es[ep] == '<' && !(ep + 1 < es.Length && es[ep + 1] == '<')) { ep++; long? v = PUnary(); return v == null ? null : v & 0xFF; }
        if (ep < es.Length && es[ep] == '>' && !(ep + 1 < es.Length && es[ep + 1] == '>')) { ep++; long? v = PUnary(); return v == null ? null : (v >> 8) & 0xFF; }
        if (Take("^")) { long? v = PUnary(); return v == null ? null : (v >> 16) & 0xFF; }
        return PPrim();
    }
    long? PPrim()
    {
        Ws();
        if (ep >= es.Length) throw new Exception("unexpected end of expression");
        char c = es[ep];
        if (c == '(') { ep++; long? v = POr(); if (!Take(")")) throw new Exception("missing )"); return v; }
        if (c == '$')
        {
            ep++; int st = ep;
            while (ep < es.Length && Uri.IsHexDigit(es[ep])) ep++;
            return long.Parse(es.Substring(st, ep - st), NumberStyles.HexNumber);
        }
        if (c == '%')
        {
            ep++; long v = 0; int st = ep;
            while (ep < es.Length && (es[ep] == '0' || es[ep] == '1')) { v = v * 2 + (es[ep] - '0'); ep++; }
            if (ep == st) throw new Exception("bad binary number");
            return v;
        }
        if (char.IsDigit(c))
        {
            int st = ep;
            while (ep < es.Length && char.IsDigit(es[ep])) ep++;
            return long.Parse(es.Substring(st, ep - st));
        }
        if (c == '\'' && ep + 2 < es.Length && es[ep + 2] == '\'') { long v = es[ep + 1]; ep += 3; return v; }
        if (char.IsLetter(c) || c == '_' || c == '@')
        {
            int st = ep;
            while (ep < es.Length && (char.IsLetterOrDigit(es[ep]) || es[ep] == '_' || es[ep] == '@')) ep++;
            string name = Full(es.Substring(st, ep - st));
            long v;
            if (Sym.TryGetValue(name, out v)) return v;
            return null;
        }
        throw new Exception("bad expression near '" + es.Substring(ep) + "'");
    }
}
