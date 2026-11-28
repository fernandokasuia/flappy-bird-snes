using System;
using System.Collections.Generic;
using System.IO;

// Builds the audio RAM images.
// Layout (same for every image):
//   $0200        driver code
//   DIR page     sample directory (10 entries) + track config (pitch L/H, volume)
//   after DIR    sound-effect samples (always loaded)
//   T0 ..        EITHER the music region (song tables, songs, instrument samples)
//                OR one user track (a long looped BRR sample, played on voice 7)
// CPU -> APU protocol:
//   $2141 = sfx voice mask, then $2140 = new counter value   (voices 0-2)
//   $2142 = song: 0 silence, 1..3 chiptunes, $80 = user track
//   $2143 = $A5: driver re-enters the IPL boot ROM so a new image can be uploaded
//   driver writes $5A to port 3 when it is initialised
public static class Sound
{
    public const int Rate = 10000;                  // sound-effect sample rate (pitch $0500)
    public const int Org = 0x0200;
    public const int Top = 0xFFC0;                  // keep clear of the IPL ROM area
    public const int TrackSrcn = 11;                // directory entry of the user track
    public const int TrackDirOff = TrackSrcn * 4;   // entry + 3 config bytes are uploaded as one 7-byte block
    public static short[][] Pcm;
    public static string[] Names = { "flap", "point", "hit" };
    public static string[] SongNames = { "Sky Hop", "Pipe Dreams", "Feather Funk", "Silver Lining", "Sanctus", "Heavy Feathers", "Crimson Moon",
        "Bronze March", "Golden Fanfare", "Inferno", "Frozen Wings", "Omega: End of Days" };

    public class Track { public string File; public byte[] Data; public byte[] Cfg; public int OrigLen; public int LoopOff; public int Pitch; }
    public class Image
    {
        public byte[] Common;                       // $0200 .. T0
        public byte[] Music;                        // T0 .. (chiptunes + instruments)
        public int T0, DirAddr;
        public List<Track> Tracks = new List<Track>();
    }

    public static Image Build(string musicDir)
    {
        Pcm = new[] { Flap(), Point(), Hit() };
        var sfx = new List<byte[]>();
        foreach (var p in Pcm) sfx.Add(Brr(p, false));
        // SRCN 3..10: square, pulse 25%, triangle, kick, snare, hi-hat, saw, sine
        // SRCN 16..20: distortion guitar, heavy kick, heavy snare, crash, glass (13-15 stay free: 12 holds the track config)
        var inst = new List<byte[]> { Brr(Square(), true), Brr(Pulse25(), true), Brr(Triangle(), true), Brr(Kick(), false), Brr(Snare(), false), Brr(Hat(), false), Brr(Saw(), true), Brr(Sine(), true) };
        var inst2 = new List<byte[]> { Brr(Distortion(), true), Brr(HeavyKick(), false), Brr(HeavySnare(), false), Brr(Crash(), false), Brr(Glass(), true) };

        // pass 1: driver code to find where the directory goes
        var s = new SpcAsm();
        int dirPos;
        var trkFix = new List<int>();
        EmitDriver(s, out dirPos, trkFix);
        int codeEnd = s.Here;
        int dirAddr = (codeEnd + 255) & ~255;
        int sfxAt = dirAddr + 128;                  // 32 directory entries
        int t0 = sfxAt;
        foreach (var b in sfx) t0 += b.Length;
        t0 = (t0 + 15) & ~15;

        s.B[dirPos] = (byte)(dirAddr >> 8);
        foreach (int f in trkFix) { int v = dirAddr + TrackDirOff + 4 + s.B[f]; s.B[f] = (byte)v; s.B[f + 1] = (byte)(v >> 8); }
        s.PadTo(t0);
        EmitMusic(s);
        var instAddr = new List<int>();
        foreach (var b in inst) { instAddr.Add(s.Here); s.E(b); }
        var inst2Addr = new List<int>();
        foreach (var b in inst2) { inst2Addr.Add(s.Here); s.E(b); }
        if (s.Here > Top) throw new Exception("music image too large");
        var img = s.Done();

        // directory + sound effects into the gap
        int a = sfxAt;
        for (int i = 0; i < sfx.Count; i++)
        {
            Dir(img, dirAddr, i, a, a);
            for (int k = 0; k < sfx[i].Length; k++) img[a - Org + k] = sfx[i][k];
            a += sfx[i].Length;
        }
        for (int i = 0; i < inst.Count; i++) Dir(img, dirAddr, 3 + i, instAddr[i], instAddr[i]);
        for (int i = 0; i < inst2.Count; i++) Dir(img, dirAddr, 16 + i, inst2Addr[i], inst2Addr[i]);

        var res = new Image { T0 = t0, DirAddr = dirAddr };
        res.Common = img.GetRange(0, t0 - Org).ToArray();
        res.Music = img.GetRange(t0 - Org, img.Count - (t0 - Org)).ToArray();

        // user tracks
        if (Directory.Exists(musicDir))
        {
            var files = Directory.GetFiles(musicDir, "*.spc");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (var f in files) res.Tracks.Add(LoadTrack(f, t0));
        }
        int maxLen = 0; foreach (var t in res.Tracks) maxLen = Math.Max(maxLen, t.Data.Length);
        Gfx.Report += "APU: driver $0200-$" + (codeEnd - 1).ToString("X4") + ", DIR $" + dirAddr.ToString("X4") + ", music/track area from $" + t0.ToString("X4") +
            " (chiptunes " + res.Music.Length + " bytes, tracks up to " + maxLen + " bytes), " + res.Tracks.Count + " tracks\n";
        return res;
    }

    static void Dir(List<byte> img, int dirAddr, int i, int start, int loop)
    {
        int d = dirAddr - Org + i * 4;
        img[d] = (byte)start; img[d + 1] = (byte)(start >> 8); img[d + 2] = (byte)loop; img[d + 3] = (byte)(loop >> 8);
    }

    // Extracts the looped BRR sample from an .spc that plays one sample on voice 0
    static Track LoadTrack(string path, int t0)
    {
        byte[] f = File.ReadAllBytes(path);
        if (f.Length < 0x10180 || !System.Text.Encoding.ASCII.GetString(f, 0, 27).StartsWith("SNES-SPC700 Sound File Data")) throw new Exception("not an SPC file: " + path);
        Func<int, byte> ram = x => f[0x100 + (x & 0xFFFF)];
        Func<int, byte> dsp = r => f[0x10100 + r];
        int dir = dsp(0x5D) << 8, srcn = dsp(0x04);
        int start = ram(dir + srcn * 4) | (ram(dir + srcn * 4 + 1) << 8);
        int loop = ram(dir + srcn * 4 + 2) | (ram(dir + srcn * 4 + 3) << 8);
        var data = new List<byte>();
        for (int p = start; ; p += 9)
        {
            if (p + 9 > 0x10000) throw new Exception("BRR runs off the end in " + path);
            for (int k = 0; k < 9; k++) data.Add(ram(p + k));
            if ((ram(p) & 1) != 0) break;
        }
        int origLen = data.Count;
        int loopOff = loop - start;
        int maxLen = (Top - t0) / 9 * 9;
        if (data.Count > maxLen)
        {
            data.RemoveRange(maxLen, data.Count - maxLen);
            data[maxLen - 9] |= 0x03;               // END + LOOP on the new last block
            if (loopOff >= maxLen) loopOff = 0;
        }
        if (loopOff < 0 || loopOff % 9 != 0) loopOff = 0;
        int pitch = dsp(0x02) | (dsp(0x03) << 8);
        int vol = dsp(0x00);
        int ls = t0, ll = t0 + loopOff;
        var cfg = new byte[] { (byte)ls, (byte)(ls >> 8), (byte)ll, (byte)(ll >> 8), (byte)pitch, (byte)(pitch >> 8), (byte)Math.Min(0x60, (int)vol) };
        return new Track { File = Path.GetFileName(path), Data = data.ToArray(), Cfg = cfg, OrigLen = origLen, LoopOff = loopOff, Pitch = pitch };
    }

    // ------------------------------------------------ SPC700 emitter
    class SpcAsm
    {
        public List<byte> B = new List<byte>();
        Dictionary<string, int> lab = new Dictionary<string, int>();
        List<KeyValuePair<int, string>> rel = new List<KeyValuePair<int, string>>();
        List<Tuple<int, string, int>> abs = new List<Tuple<int, string, int>>();
        public int Here { get { return Org + B.Count; } }
        public void L(string n) { if (lab.ContainsKey(n)) throw new Exception("dup SPC label " + n); lab[n] = Here; }
        public void E(params int[] x) { foreach (int v in x) B.Add((byte)v); }
        public void E(byte[] x) { B.AddRange(x); }
        public void Rel(int op, string t) { E(op); rel.Add(new KeyValuePair<int, string>(B.Count, t)); E(0); }
        public void Abs(int op, string t, int off = 0) { E(op); abs.Add(Tuple.Create(B.Count, t, off)); E(0, 0); }
        public void Call(string t) { Abs(0x3F, t); }
        public void Word(string t) { abs.Add(Tuple.Create(B.Count, t, 0)); E(0, 0); }
        public void PadTo(int addr) { while (Here < addr) B.Add(0); }
        public List<byte> Done()
        {
            foreach (var r in rel)
            {
                int d = lab[r.Value] - (Org + r.Key + 1);
                if (d < -128 || d > 127) throw new Exception("SPC branch out of range to " + r.Value);
                B[r.Key] = (byte)d;
            }
            foreach (var a in abs) { int v = lab[a.Item2] + a.Item3; B[a.Item1] = (byte)v; B[a.Item1 + 1] = (byte)(v >> 8); }
            return B;
        }
    }

    // driver zero page: $00 sfx counter, $01 song, $02 tempo, $03 tempo acc, $04/05 order ptr,
    // $06/07 pattern ptr, $08 row, $09 key-on mask, $0A key-off mask, $0B key-off pending,
    // $0C track key-on pending, $0D DSP voice base, $0E/0F song ptr, $10/$11 temp, $12/13 order start,
    // $20-23 channel instrument, $24-27 channel flags
    static void EmitDriver(SpcAsm s, out int dirPos, List<int> trkFix)
    {
        // ---- init
        s.E(0x20);                                  // clrp
        s.E(0xCD, 0xEF, 0xBD);                      // mov x,#$EF ; mov sp,x
        s.E(0xCD, 0x00);                            // mov x,#0
        s.L("init");
        s.Abs(0xF5, "dsptab");                      // mov a,!dsptab+x
        s.E(0x68, 0xFF); s.Rel(0xF0, "initdone");   // cmp a,#$FF ; beq
        s.E(0xC4, 0xF2, 0x3D);                      // mov $F2,a ; inc x
        s.Abs(0xF5, "dsptab");
        s.E(0xC4, 0xF3, 0x3D);                      // mov $F3,a ; inc x
        s.Rel(0x2F, "init");
        s.L("initdone");
        s.E(0x8F, 160, 0xFA);                       // timer 0: 8 kHz / 160 = 50 Hz
        s.E(0x8F, 0x31, 0xF1);                      // clear input ports, start timer 0, IPL ROM off
        s.E(0x8F, 0, 0x00, 0x8F, 0, 0x01, 0x8F, 0, 0x09, 0x8F, 0, 0x0B, 0x8F, 0, 0x0C);
        s.E(0x8F, 0x5A, 0xF7);                      // tell the CPU we are ready
        // ---- main loop
        s.L("main");
        s.E(0xE4, 0xF7, 0x68, 0xA5); s.Rel(0xD0, "m1");     // reload request?
        s.E(0x8F, 0x6C, 0xF2, 0x8F, 0xE0, 0xF3);            // FLG: reset + mute (silence)
        s.E(0x8F, 0x00, 0xF7);                              // clear ready flag
        s.E(0x8F, 0xB0, 0xF1);                              // IPL ROM on, clear input ports
        s.E(0x5F, 0xC0, 0xFF);                              // jmp $FFC0 (IPL boot ROM)
        s.L("m1");
        s.E(0xE4, 0xF4, 0x64, 0xF4); s.Rel(0xD0, "nosfx");  // mov a,$F4 ; cmp a,$F4 ; bne
        s.E(0x64, 0x00); s.Rel(0xF0, "nosfx");              // cmp a,$00 ; beq
        s.E(0xC4, 0x00);                                    // mov $00,a
        s.E(0xE4, 0xF5, 0x04, 0x09, 0xC4, 0x09);            // key-on mask |= sfx voices
        s.L("nosfx");
        s.E(0xE4, 0xF6, 0x64, 0xF6); s.Rel(0xD0, "nosong");
        s.E(0x64, 0x01); s.Rel(0xF0, "nosong");
        s.Call("startsong");
        s.L("nosong");
        s.E(0xE4, 0xFD); s.Rel(0xF0, "flush");              // timer 0 ticked?
        s.Call("tick");
        s.L("flush");
        s.E(0xE4, 0x09); s.Rel(0xF0, "main");
        s.E(0x8F, 0x4C, 0xF2, 0xC4, 0xF3, 0x8F, 0, 0x09);   // KON = mask ; mask = 0
        s.Rel(0x2F, "main");

        // ---- startsong (A = song number)
        s.L("startsong");
        s.E(0xC4, 0x01);
        s.E(0x8F, 0x5C, 0xF2, 0x8F, 0xF8, 0xF3, 0x8F, 1, 0x0B);   // key off voices 3-7
        s.E(0x68, 0x00); s.Rel(0xD0, "ss0"); s.E(0x6F);
        s.L("ss0");
        s.E(0x68, 0x80); s.Rel(0xD0, "ss1");
        // user track on voice 7: direct gain, pitch/volume from the track config
        s.E(0x8F, 0x74, 0xF2, 0x8F, TrackSrcn, 0xF3);
        s.E(0x8F, 0x75, 0xF2, 0x8F, 0x00, 0xF3);
        s.E(0x8F, 0x77, 0xF2, 0x8F, 0x7F, 0xF3);
        s.E(0xE5); trkFix.Add(s.B.Count); s.E(0, 0);       // mov a,!trkcfg+0
        s.E(0x8F, 0x72, 0xF2, 0xC4, 0xF3);
        s.E(0xE5); trkFix.Add(s.B.Count); s.E(1, 0);       // mov a,!trkcfg+1
        s.E(0x8F, 0x73, 0xF2, 0xC4, 0xF3);
        s.E(0xE5); trkFix.Add(s.B.Count); s.E(2, 0);       // mov a,!trkcfg+2
        s.E(0x8F, 0x70, 0xF2, 0xC4, 0xF3, 0x8F, 0x71, 0xF2, 0xC4, 0xF3);
        s.E(0x8F, 1, 0x0C, 0x6F);                           // key on at the next tick
        s.L("ss1");
        s.E(0x9C, 0x1C, 0x5D);                      // dec a ; asl a ; mov x,a
        s.Abs(0xF5, "songtab"); s.E(0xC4, 0x0E);
        s.Abs(0xF5, "songtab", 1); s.E(0xC4, 0x0F);
        s.E(0x8D, 0x00, 0xF7, 0x0E, 0xC4, 0x02);    // tempo = [$0E]+0
        s.E(0xCD, 0x00);
        s.L("chl");
        s.E(0x7D, 0x60, 0x88, 1, 0xFD);             // y = ch+1
        s.E(0xF7, 0x0E, 0xD4, 0x20);                // instrument -> $20+x
        s.E(0x1C, 0x1C, 0xFD);                      // y = inst*4
        s.E(0x7D, 0x60, 0x88, 3, 0x9F, 0xC4, 0x0D); // DSP base = (ch+3)<<4
        s.E(0x08, 4, 0xC4, 0xF2); s.Abs(0xF6, "insttab"); s.E(0xC4, 0xF3);        // SRCN
        s.E(0xE4, 0x0D, 0x08, 5, 0xC4, 0xF2); s.Abs(0xF6, "insttab", 1); s.E(0xC4, 0xF3);   // ADSR1
        s.E(0xE4, 0x0D, 0x08, 6, 0xC4, 0xF2); s.Abs(0xF6, "insttab", 2); s.E(0xC4, 0xF3);   // ADSR2
        s.Abs(0xF6, "insttab", 3); s.E(0xD4, 0x24);                                // flags
        s.E(0x7D, 0x60, 0x88, 5, 0xFD, 0xF7, 0x0E, 0xC4, 0x10);                  // volume
        s.E(0xE4, 0x0D, 0xC4, 0xF2, 0xE4, 0x10, 0xC4, 0xF3);
        s.E(0xE4, 0x0D, 0x08, 1, 0xC4, 0xF2, 0xE4, 0x10, 0xC4, 0xF3);
        s.E(0x3D, 0xC8, 4); s.Rel(0xD0, "chl");
        s.E(0xE4, 0x0E, 0x60, 0x88, 9, 0xC4, 0x12, 0xE4, 0x0F, 0x88, 0, 0xC4, 0x13);  // order start
        s.E(0xE4, 0x12, 0xC4, 0x04, 0xE4, 0x13, 0xC4, 0x05);
        s.Call("loadpat");
        s.E(0x8F, 0, 0x08, 0x8F, 0xFF, 0x03);       // row 0, play it on the next tick
        s.E(0x6F);

        // ---- loadpat: pattern ptr = word at order ptr (0 = loop to order start)
        s.L("loadpat");
        s.E(0x8D, 0, 0xF7, 0x04, 0xC4, 0x06, 0xFC, 0xF7, 0x04, 0xC4, 0x07);
        s.E(0x04, 0x06); s.Rel(0xD0, "lpok");
        s.E(0xE4, 0x12, 0xC4, 0x04, 0xE4, 0x13, 0xC4, 0x05);
        s.Rel(0x2F, "loadpat");
        s.L("lpok");
        s.E(0x6F);

        // ---- tick (50 Hz)
        s.L("tick");
        s.E(0xE4, 0x0B); s.Rel(0xF0, "tk1");
        s.E(0x8F, 0x5C, 0xF2, 0x8F, 0, 0xF3, 0x8F, 0, 0x0B);  // release previous key-offs
        s.L("tk1");
        s.E(0xE4, 0x0C); s.Rel(0xF0, "tk1b");
        s.E(0x8F, 0, 0x0C, 0xE8, 0x80, 0x04, 0x09, 0xC4, 0x09); // track: key on voice 7
        s.L("tk1b");
        s.E(0xE4, 0x01); s.Rel(0xF0, "tkret");
        s.Rel(0x30, "tkret");                                  // bmi: track mode has no sequencer
        s.E(0xE4, 0x03, 0x60, 0x84, 0x02, 0xC4, 0x03);        // acc += tempo
        s.Rel(0x90, "tkret");
        s.E(0x8F, 0, 0x0A);
        s.E(0xE4, 0x08, 0x1C, 0x1C, 0xFD);                    // y = row*4
        s.E(0xCD, 0);
        s.L("tch");
        s.E(0xF7, 0x06); s.Rel(0xF0, "tnext");
        s.Call("chnote");
        s.L("tnext");
        s.E(0xFC, 0x3D, 0xC8, 4); s.Rel(0xD0, "tch");
        s.E(0xE4, 0x0A); s.Rel(0xF0, "tk2");
        s.E(0x8F, 0x5C, 0xF2, 0xC4, 0xF3, 0x8F, 1, 0x0B);     // KOFF = mask
        s.L("tk2");
        s.E(0xAB, 0x08, 0xE4, 0x08, 0x68, 32); s.Rel(0xD0, "tkret");
        s.E(0x8F, 0, 0x08);
        s.E(0xE4, 0x04, 0x60, 0x88, 2, 0xC4, 0x04, 0xE4, 0x05, 0x88, 0, 0xC4, 0x05);
        s.Call("loadpat");
        s.L("tkret");
        s.E(0x6F);

        // ---- chnote: A = row byte (1 = off, >=2 = note), X = channel, Y preserved
        s.L("chnote");
        s.E(0x68, 1); s.Rel(0xD0, "cn1");
        s.Abs(0xF5, "vbit"); s.E(0x04, 0x0A, 0xC4, 0x0A, 0x6F);
        s.L("cn1");
        s.E(0xC4, 0x10);
        s.E(0x7D, 0x60, 0x88, 3, 0x9F, 0xC4, 0x0D);
        s.E(0x6D);                                            // push y
        s.E(0xF4, 0x24); s.Rel(0xF0, "cnmel");
        // drum: SRCN = base + note-2, fixed pitch $0800
        s.E(0xF4, 0x20, 0x1C, 0x1C, 0xFD); s.Abs(0xF6, "insttab");
        s.E(0x60, 0x84, 0x10, 0x80, 0xA8, 2, 0xC4, 0x11);
        s.E(0xE4, 0x0D, 0x08, 4, 0xC4, 0xF2, 0xE4, 0x11, 0xC4, 0xF3);
        s.E(0xE4, 0x0D, 0x08, 2, 0xC4, 0xF2, 0x8F, 0x00, 0xF3);
        s.E(0xE4, 0x0D, 0x08, 3, 0xC4, 0xF2, 0x8F, 0x08, 0xF3);
        s.Rel(0x2F, "cnkon");
        s.L("cnmel");
        s.E(0xE4, 0x10, 0x80, 0xA8, 2, 0x1C, 0xFD);         // y = (note-2)*2
        s.Abs(0xF6, "pitch"); s.E(0xC4, 0x11);
        s.Abs(0xF6, "pitch", 1); s.E(0x2D);                   // push a
        s.E(0xE4, 0x0D, 0x08, 2, 0xC4, 0xF2, 0xE4, 0x11, 0xC4, 0xF3);
        s.E(0xE4, 0x0D, 0x08, 3, 0xC4, 0xF2, 0xAE, 0xC4, 0xF3);   // pop a
        s.L("cnkon");
        s.E(0xEE);                                            // pop y
        s.Abs(0xF5, "vbit"); s.E(0x04, 0x09, 0xC4, 0x09, 0x6F);

        // ---- tables used by the code
        s.L("vbit"); s.E(0x08, 0x10, 0x20, 0x40);
        s.L("dsptab");
        s.E(0x6C, 0x60, 0x5C, 0xFF, 0x0C, 0x7F, 0x1C, 0x7F, 0x2C, 0, 0x3C, 0, 0x4D, 0, 0x3D, 0, 0x2D, 0, 0x7D, 0, 0x6D, 0xFF, 0x5D);
        dirPos = s.B.Count; s.E(0x00);              // DIR page, patched later
        for (int v = 0; v < 3; v++)
        {
            int b = v << 4;
            s.E(b + 0, 0x60, b + 1, 0x60, b + 2, 0x00, b + 3, 0x05, b + 4, v, b + 5, 0x00, b + 7, 0x7F);
        }
        s.E(0x5C, 0x00, 0x6C, 0x20, 0xFF);
    }

    // song data lives in the music region (only loaded with the chiptune image)
    static void EmitMusic(SpcAsm s)
    {
        // instruments: SRCN, ADSR1, ADSR2, flags (1 = drum kit)
        s.L("insttab");
        s.E(4, 0xCF, 0xAA, 0);      // 0 lead (pulse 25%)
        s.E(5, 0xCF, 0xC8, 0);      // 1 bass (triangle)
        s.E(3, 0xCF, 0x6C, 0);      // 2 harmony (square, plucky)
        s.E(6, 0x8F, 0xE0, 1);      // 3 drums (samples 6,7,8)
        s.E(3, 0x8A, 0xE0, 0);      // 4 organ (square, slow attack, full sustain)
        s.E(9, 0xFF, 0xC5, 0);      // 5 guitar (saw, long sustain)
        s.E(10, 0xFF, 0x2E, 0);     // 6 bell (sine, fast decay)
        s.E(9, 0xCF, 0xAC, 0);      // 7 dark lead (saw)
        s.E(4, 0x86, 0xE0, 0);      // 8 choir pad (pulse, slow attack)
        s.E(9, 0xCF, 0xC8, 0);      // 9 saw bass
        s.E(9, 0x8B, 0xEA, 0);      // 10 brass (saw, soft attack)
        s.E(16, 0xFF, 0xF0, 0);     // 11 distortion guitar (full sustain)
        s.E(17, 0x8F, 0xE0, 1);     // 12 heavy drums (samples 17,18,19 = kick, snare, crash)
        s.E(20, 0xFF, 0x52, 0);     // 13 glass bell (ice)
        s.E(16, 0xFF, 0xD2, 0);     // 14 palm-muted guitar (short)
        s.L("pitch");
        for (int m = 36; m <= 96; m++)
        {
            int p = (int)Math.Round(440.0 * Math.Pow(2, (m - 69) / 12.0) * 32 * 4096 / 32000);
            s.E(p & 0xFF, p >> 8);
        }
        var songs = Songs();
        s.L("songtab");
        for (int i = 0; i < songs.Count; i++) s.Word("song" + i);
        for (int i = 0; i < songs.Count; i++)
        {
            var sg = songs[i];
            s.L("song" + i);
            s.E((int)Math.Round(sg.Bpm / 60.0 * 4 * 256 / 50));
            s.E(sg.Inst);                           // ch0 lead, ch1 harmony, ch2 bass, ch3 drums
            s.E(sg.Vol);                            // channel volumes
            foreach (int o in sg.Order) s.Word("s" + i + "p" + o);
            s.E(0, 0);
            for (int p = 0; p < sg.Melody.Length; p++)
            {
                s.L("s" + i + "p" + p);
                s.E(Pattern(sg, p));
            }
        }
    }

    // ------------------------------------------------ songs (original compositions)
    // Harm: 0 = 8th-note arpeggio, 1 = held chord tones, 2 = 16th-note sparkle, 3 = power-chord chug
    // Bass: 0 = root/octave/fifth, 1 = 8th-note chug, 2 = long notes
    class Song
    {
        public int Bpm; public string[] Chords; public string[] Melody; public string Drums; public int[] Order;
        public int[] Inst = { 0, 2, 1, 3 }; public int[] Vol = { 0x40, 0x1C, 0x3C, 0x38 }; public int Harm, Bass;
    }

    // song numbers: 1-3 chiptunes, 4 Silver, 5 Sancto, 6 Metal, 7 Blood, 8 Bronze, 9 Gold, 10 Fire, 11 Ice, 12 OMEGA
    static List<Song> Songs()
    {
        return new List<Song> {
            new Song {   // "Sky Hop" - bright, C major
                Bpm = 150,
                Chords = new[] { "C", "G", "Am", "F", "F", "G" },
                Melody = new[] {
                    "E5 . . . G5 . . . C6 . . . G5 . E5 . D5 . . . G5 . . . B5 . . . A5 . G5 .",
                    "A5 . . . C6 . A5 . E5 . . . A5 . . . F5 . . . A5 . C6 . A5 . . . G5 . F5 .",
                    "F5 . A5 . C6 . A5 . F5 . A5 . C6 . D6 . D6 . . . B5 . . . G5 . . . - . . ." },
                Drums = "K . H . S . H . K . K . S . H H",
                Order = new[] { 0, 1, 0, 2 } },
            new Song {   // "Pipe Dreams" - A minor
                Bpm = 130,
                Chords = new[] { "Am", "Em", "F", "G", "Dm", "E" },
                Melody = new[] {
                    "A4 . C5 . E5 . . . D5 . C5 . B4 . . . G4 . B4 . E5 . . . - . . . E5 . G5 .",
                    "A5 . . . G5 . F5 . E5 . . . C5 . . . D5 . . . E5 . F5 . G5 . . . - . . .",
                    "F5 . E5 . D5 . . . A4 . . . D5 . F5 . E5 . . . G#4 . . . B4 . . . E5 . . ." },
                Drums = "K . H . S . H K . K H . S . H .",
                Order = new[] { 0, 1, 0, 2 } },
            new Song {   // "Feather Funk" - G major, syncopated
                Bpm = 160,
                Chords = new[] { "G", "Em", "C", "D", "C", "D" },
                Melody = new[] {
                    "G5 . . B5 . . D6 . - . B5 . D6 . . . E6 . . D6 . . B5 . - . G5 . B5 . . .",
                    "C6 . . B5 . . A5 . G5 . . . E5 . G5 . F#5 . . A5 . . D6 . C6 . . . A5 . F#5 .",
                    "E5 . G5 . C6 . . . E6 . . . D6 . C6 . D6 . . . . . F#5 . A5 . . . D6 . . ." },
                Drums = "K . H K S . H . K K H . S . H S",
                Order = new[] { 0, 1, 0, 2 } },
            new Song {   // "Silver Lining" (Silver Bird) - D major, bells over a sparkling arpeggio
                Bpm = 140,
                Chords = new[] { "D", "A", "Bm", "G", "G", "A" },
                Melody = new[] {
                    "F#6 . . . E6 . D6 . A5 . . . D6 . F#6 . E6 . . . C#6 . . . A5 . . . E6 . . .",
                    "D6 . . . F#6 . . . B5 . . . D6 . C#6 . B5 . . . D6 . . . G5 . . . B5 . . .",
                    "G5 . B5 . D6 . G6 . F#6 . . . E6 . . . E6 . . . C#6 . A5 . E6 . . . - . . ." },
                Drums = "K . H . S . H . K . H . S . H H",
                Order = new[] { 0, 1, 0, 2 },
                Inst = new[] { 6, 1, 1, 3 }, Vol = new[] { 0x4C, 0x16, 0x34, 0x2C }, Harm = 2 },
            new Song {   // "Sanctus" (Sancto Bird) - D minor chant on organ
                Bpm = 80,
                Chords = new[] { "Dm", "C", "A#", "A", "Gm", "A" },
                Melody = new[] {
                    "D5 . . . F5 . . . A5 . . . G5 . F5 . E5 . . . G5 . . . C5 . . . E5 . . .",
                    "F5 . . . E5 . D5 . A#4 . . . . . . . A4 . . . C#5 . . . E5 . . . A5 . . .",
                    "G5 . . . F5 . . . D5 . . . E5 . F5 . E5 . . . . . . . C#5 . . . A4 . . ." },
                Drums = "K . . . . . . . . . . . . . . .",
                Order = new[] { 0, 1, 0, 2 },
                Inst = new[] { 4, 8, 1, 3 }, Vol = new[] { 0x3C, 0x22, 0x38, 0x20 }, Harm = 1, Bass = 2 },
            new Song {   // "Heavy Feathers" (Metal Bird) - E minor, guitars and double kick
                Bpm = 176,
                Chords = new[] { "E5", "E5", "C5", "D5", "C5", "D5" },
                Melody = new[] {
                    "E5 . G5 A5 B5 . A5 G5 E5 . D5 E5 G5 . E5 . E5 . G5 A5 B5 . D6 B5 A5 . G5 A5 B5 . . .",
                    "C6 . B5 A5 G5 . A5 . D6 . C6 B5 A5 . F#5 . G5 . A5 B5 C6 . B5 . E6 . D6 . B5 . . .",
                    "E6 . D6 . B5 . A5 . G5 . A5 . B5 . D6 . E6 . . . B5 . . . E6 . . . - . . ." },
                Drums = "K K H K S K H K K K H K S K S S",
                Order = new[] { 0, 1, 0, 2 },
                Inst = new[] { 5, 5, 9, 3 }, Vol = new[] { 0x30, 0x1C, 0x2E, 0x3A }, Harm = 3, Bass = 1 },
            new Song {   // "Crimson Moon" (Blood Bird) - C harmonic minor, dark and slow
                Bpm = 96,
                Chords = new[] { "Cm", "G#", "Fm", "G", "G#", "G" },
                Melody = new[] {
                    "C5 . . . D#5 . . . G5 . . . F5 . D#5 . G#5 . . . G5 . . . D#5 . . . C5 . . .",
                    "F5 . . . G#5 . . . C6 . . . B5 . . . D5 . . . F5 . . . G5 . . . B4 . . .",
                    "C6 . . . G#5 . . . F5 . . . D#5 . D5 . B4 . . . D5 . . . G5 . . . - . . ." },
                Drums = "K . . . . . K . S . . . . . . .",
                Order = new[] { 0, 1, 0, 2 },
                Inst = new[] { 7, 8, 1, 3 }, Vol = new[] { 0x34, 0x1E, 0x3C, 0x34 }, Harm = 1, Bass = 2 },
            new Song {   // "Bronze March" (Bronze Bird) - F major, proud brass march
                Bpm = 116,
                Chords = new[] { "F", "C", "A#", "F", "Dm", "C" },
                Melody = new[] {
                    "F5 . . . F5 . A5 . C6 . . . A5 . F5 . E5 . . . G5 . . . C6 . . . A5 . G5 .",
                    "A#5 . . . A5 . G5 . F5 . . . D5 . F5 . A5 . . . G5 . F5 . E5 . . . . . . .",
                    "D5 . F5 . A5 . D6 . C6 . A5 . F5 . . . E5 . G5 . C6 . . . C6 . E5 . G5 . . ." },
                Drums = "K . S S K . S . K . S S K S S S",
                Order = new[] { 0, 1, 0, 2 },
                Inst = new[] { 10, 4, 1, 3 }, Vol = new[] { 0x3A, 0x16, 0x3A, 0x34 }, Harm = 0 },
            new Song {   // "Golden Fanfare" (Gold Bird) - C major, triumphant and bright
                Bpm = 152,
                Chords = new[] { "C", "F", "G", "C", "Am", "G" },
                Melody = new[] {
                    "C6 . . G5 C6 . E6 . G6 . . . E6 . C6 . F6 . . . E6 . D6 . C6 . A5 . C6 . . .",
                    "D6 . . . B5 . G5 . D6 . . . G6 . . . E6 . D6 . C6 . E6 . G6 . . . - . . .",
                    "A5 . C6 . E6 . A6 . G6 . . . E6 . C6 . D6 . . . G6 . . . G6 . F6 . D6 . B5 ." },
                Drums = "K . H . S . H K K . H . S . S H",
                Order = new[] { 0, 1, 0, 2 },
                Inst = new[] { 0, 6, 1, 3 }, Vol = new[] { 0x3E, 0x26, 0x38, 0x34 }, Harm = 2 },
            new Song {   // "Inferno" (Fire Bird) - E Phrygian, fast and burning
                Bpm = 184,
                Chords = new[] { "Em", "F", "Em", "D", "C", "B" },
                Melody = new[] {
                    "E5 . F5 G#5 A5 . G#5 F5 E5 . . . B5 . . . C6 . B5 A5 G#5 . F5 . E5 . F5 . G#5 . . .",
                    "B5 . A5 G#5 A5 . B5 . E6 . . . D6 . C6 . D6 . C6 B5 A5 . B5 . F#5 . . . A5 . . .",
                    "C6 . B5 A5 G#5 . A5 . E5 . . . G#5 . A5 . B5 . . . D#6 . . . B5 . . . - . . ." },
                Drums = "K . H K S . H . K K H . S . S S",
                Order = new[] { 0, 1, 0, 2 },
                Inst = new[] { 7, 5, 9, 3 }, Vol = new[] { 0x34, 0x18, 0x34, 0x3A }, Harm = 3, Bass = 1 },
            new Song {   // "Frozen Wings" (Ice Bird) - F# minor, glassy and calm
                Bpm = 104,
                Chords = new[] { "F#m", "D", "A", "E", "Bm", "C#" },
                Melody = new[] {
                    "C#6 . . . F#6 . . . E6 . C#6 . A5 . . . D6 . . . F#6 . . . A6 . . . F#6 . . .",
                    "E6 . . . C#6 . . . A5 . . . C#6 . E6 . G#5 . . . B5 . . . E6 . . . - . . .",
                    "D6 . . . F#6 . . . B5 . D6 . F#6 . . . F6 . . . C#6 . . . G#5 . . . C#6 . . ." },
                Drums = "K . . . H . . . S . . . H . . H",
                Order = new[] { 0, 1, 0, 2 },
                Inst = new[] { 13, 6, 1, 3 }, Vol = new[] { 0x48, 0x18, 0x34, 0x22 }, Harm = 2, Bass = 2 },
            new Song {   // "Omega: End of Days" (OMEGA BIRD) - D Locrian riffs, distorted guitars, blast beats
                Bpm = 208,
                Chords = new[] { "D5", "D#5", "D5", "A#5", "G#5", "A5" },
                Melody = new[] {
                    "D5 . D5 D#5 D5 . F5 . D5 . G#5 . A5 . G#5 F5 D#5 . D#5 F5 D#5 . G5 . G#5 . A#5 . A5 . . .",
                    "D6 . . . C#6 . D6 . A5 . . . G#5 . F5 . A#5 . A5 . G#5 . F5 . D5 . D#5 . D5 . . .",
                    "G#5 . G#5 A5 G#5 . F5 . D5 . . . D#5 . F5 . A5 . A5 A#5 A5 . G#5 . A5 . . . - . . ." },
                Drums = "H K S K H K S K H K S K S S S S",
                Order = new[] { 0, 1, 0, 2 },
                Inst = new[] { 11, 14, 9, 12 }, Vol = new[] { 0x2C, 0x26, 0x34, 0x40 }, Harm = 3, Bass = 1 },
        };
    }

    static readonly string[] PcNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

    static int Midi(string n)
    {
        string name = n.Substring(0, n.Length - 1);
        int oct = n[n.Length - 1] - '0';
        int pc = Array.IndexOf(PcNames, name);
        if (pc < 0) throw new Exception("bad note " + n);
        return (oct + 1) * 12 + pc;
    }

    static int NoteByte(int midi)
    {
        if (midi < 36 || midi > 96) throw new Exception("note out of range " + midi);
        return midi - 36 + 2;
    }

    static int[] Pattern(Song sg, int p)
    {
        var rows = new int[32 * 4];
        string[] mel = sg.Melody[p].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        string[] dr = sg.Drums.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (mel.Length != 32 || dr.Length != 16) throw new Exception("pattern length");
        for (int r = 0; r < 32; r++)
        {
            string t = mel[r];
            rows[r * 4 + 0] = t == "." ? 0 : (t == "-" ? 1 : NoteByte(Midi(t)));
            string d = dr[r & 15];
            rows[r * 4 + 3] = d == "K" ? 2 : (d == "S" ? 3 : (d == "H" ? 4 : 0));
        }
        int[] arp = { 0, -1, 7, 12, 7, -1, 0, -1 };     // -1 = chord third
        int[] bassStd = { 0, 99, 1, 99, 12, 99, 1, 99, 7, 99, 1, 99, 12, 99, 7, 99 };    // 99 = hold, 1 = off
        int[] bassChug = { 0, 99, 0, 99, 0, 99, 12, 99, 0, 99, 0, 99, 0, 99, 7, 99 };
        int[] bassLong = { 0, 99, 99, 99, 99, 99, 99, 99, 12, 99, 99, 99, 99, 99, 99, 99 };
        int[] bassPat = sg.Bass == 1 ? bassChug : (sg.Bass == 2 ? bassLong : bassStd);
        for (int bar = 0; bar < 2; bar++)
        {
            string ch = sg.Chords[p * 2 + bar];
            bool minor = ch.EndsWith("m"), power = ch.EndsWith("5");
            int pc = Array.IndexOf(PcNames, (minor || power) ? ch.Substring(0, ch.Length - 1) : ch);
            if (pc < 0) throw new Exception("bad chord " + ch);
            int third = power ? 7 : (minor ? 3 : 4);
            for (int k = 0; k < 16; k++)
            {
                int r = (bar * 16 + k) * 4 + 1, note = -1;
                switch (sg.Harm)
                {
                    case 0: if ((k & 1) == 0) { int iv = arp[k / 2]; note = 60 + pc + (iv < 0 ? third : iv); } break;
                    case 1: if (k == 0) note = 60 + pc + third; else if (k == 8) note = 60 + pc + 7; break;
                    case 2: { int[] sp = { 0, third, 7, 12 }; note = 72 + pc + sp[k & 3]; if (note > 96) note -= 12; break; }
                    case 3: if ((k & 1) == 0) note = 48 + pc + ((k & 2) != 0 ? 7 : 0); break;
                }
                if (note >= 0) rows[r] = NoteByte(note);
            }
            for (int k = 0; k < 16; k++)
            {
                int b = bassPat[k];
                int r = (bar * 16 + k) * 4 + 2;
                if (b == 99) continue;
                rows[r] = (b == 1 && k != 0) ? 1 : NoteByte(36 + pc + b);
            }
        }
        return rows;
    }

    // ------------------------------------------------ synthesis
    static short[] Normalize(double[] d, double peakOut)
    {
        double peak = 1e-9;
        foreach (double v in d) peak = Math.Max(peak, Math.Abs(v));
        var r = new short[d.Length];
        for (int i = 0; i < d.Length; i++) r[i] = (short)Math.Round(d[i] / peak * peakOut);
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
            double a = 0.09 + 0.40 * Math.Sin(Math.PI * t);
            double w = rnd.NextDouble() * 2 - 1;
            lp += a * (w - lp); lp2 += a * (lp - lp2);
            d[i] = (lp - 0.6 * lp2) * env;
        }
        return Normalize(d, 11000);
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
            d[i] = (Math.Sin(ph) + 0.2 * Math.Sin(2 * ph)) * env;
        }
        return Normalize(d, 11000);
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
            lp += 0.55 * ((rnd.NextDouble() * 2 - 1) - lp);
            double noise = lp * Math.Exp(-t * 35);
            d[i] = (0.9 * tone + 0.7 * noise) * Math.Min(1, t / 0.002);
        }
        return Normalize(d, 11000);
    }

    // single-cycle instrument waves (32 samples, looped)
    static short[] Square() { var r = new short[32]; for (int i = 0; i < 32; i++) r[i] = (short)(i < 16 ? 5000 : -5000); return r; }
    static short[] Pulse25() { var r = new short[32]; for (int i = 0; i < 32; i++) r[i] = (short)(i < 8 ? 5250 : -1750); return r; }
    static short[] Triangle()
    {
        var r = new short[32];
        for (int i = 0; i < 32; i++) r[i] = (short)Math.Round(7000 * (i < 16 ? (i - 8) / 8.0 : (24 - i) / 8.0));
        return r;
    }

    static short[] Saw() { var r = new short[32]; for (int i = 0; i < 32; i++) r[i] = (short)Math.Round(-5000 + 10000 * i / 31.0); return r; }
    static short[] Sine() { var r = new short[32]; for (int i = 0; i < 32; i++) r[i] = (short)Math.Round(6500 * Math.Sin(2 * Math.PI * i / 32)); return r; }

    // distorted guitar: two detuned saws, overdriven and clipped (64 samples = 2 cycles)
    static short[] Distortion()
    {
        var r = new short[64];
        for (int i = 0; i < 64; i++)
        {
            double t = i / 64.0;
            double a = 2 * (2 * t % 1.0) - 1, b = 2 * ((2 * t * 1.5) % 1.0) - 1;    // root + fifth
            double x = Math.Tanh(3.2 * (0.7 * a + 0.45 * b));
            r[i] = (short)Math.Round(6200 * Math.Max(-0.92, Math.Min(0.92, x)));
        }
        return r;
    }

    // glassy bell for the ice theme: sine + inharmonic shimmer (32 samples)
    static short[] Glass()
    {
        var r = new short[32];
        for (int i = 0; i < 32; i++) { double ph = 2 * Math.PI * i / 32; r[i] = (short)Math.Round(5200 * Math.Sin(ph) + 1800 * Math.Sin(3 * ph) + 900 * Math.Sin(5 * ph)); }
        return r;
    }

    // drums are rendered at 16 kHz (played at pitch $0800)
    static short[] HeavyKick()
    {
        int n = (int)(0.22 * DrumRate); var d = new double[n]; double ph = 0; var rnd = new Random(11);
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)DrumRate;
            ph += 2 * Math.PI * (40 + 160 * Math.Exp(-t * 38)) / DrumRate;
            double click = (rnd.NextDouble() * 2 - 1) * Math.Exp(-t * 400);
            d[i] = Math.Tanh(2.2 * Math.Sin(ph) * Math.Exp(-t * 11)) + 0.5 * click;
        }
        return Normalize(d, 11000);
    }

    static short[] HeavySnare()
    {
        int n = (int)(0.22 * DrumRate); var d = new double[n]; var rnd = new Random(13); double ph = 0, lp = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)DrumRate;
            ph += 2 * Math.PI * 175 / DrumRate;
            double w = rnd.NextDouble() * 2 - 1; lp += 0.7 * (w - lp);
            d[i] = Math.Tanh(1.8 * (lp * Math.Exp(-t * 14) + 0.8 * Math.Sin(ph) * Math.Exp(-t * 28))) * Math.Min(1, t / 0.001);
        }
        return Normalize(d, 9500);
    }

    static short[] Crash()
    {
        int n = (int)(0.45 * DrumRate); var d = new double[n]; var rnd = new Random(17); double lp = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)DrumRate;
            double w = rnd.NextDouble() * 2 - 1;
            lp += 0.35 * (w - lp);
            d[i] = (w - lp) * Math.Exp(-t * 7) * Math.Min(1, t / 0.002);
        }
        return Normalize(d, 6500);
    }

    const int DrumRate = 16000;

    static short[] Kick()
    {
        int n = (int)(0.18 * DrumRate); var d = new double[n]; double ph = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)DrumRate;
            ph += 2 * Math.PI * (45 + 110 * Math.Exp(-t * 30)) / DrumRate;
            d[i] = Math.Sin(ph) * Math.Exp(-t * 14) * Math.Min(1, t / 0.001);
        }
        return Normalize(d, 10000);
    }

    static short[] Snare()
    {
        int n = (int)(0.16 * DrumRate); var d = new double[n]; var rnd = new Random(5); double ph = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)DrumRate;
            ph += 2 * Math.PI * 190 / DrumRate;
            d[i] = ((rnd.NextDouble() * 2 - 1) * Math.Exp(-t * 22) + 0.6 * Math.Sin(ph) * Math.Exp(-t * 35)) * Math.Min(1, t / 0.001);
        }
        return Normalize(d, 8000);
    }

    static short[] Hat()
    {
        int n = (int)(0.05 * DrumRate); var d = new double[n]; var rnd = new Random(8); double lp = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)DrumRate;
            double w = rnd.NextDouble() * 2 - 1;
            lp += 0.5 * (w - lp);
            d[i] = (w - lp) * Math.Exp(-t * 70);
        }
        return Normalize(d, 5000);
    }

    // ------------------------------------------------ BRR encoder (filters 0/1, brute force)
    // looped samples: no padding, filter 0 only, END+LOOP on the last block
    public static byte[] Brr(short[] pcm, bool loop)
    {
        int len = loop ? pcm.Length : (pcm.Length + 15) / 16 * 16 + 16;
        if (loop && pcm.Length % 16 != 0) throw new Exception("looped sample must be a multiple of 16");
        var s = new int[len];
        for (int i = 0; i < pcm.Length; i++) s[i] = pcm[i];
        var o = new List<byte>();
        int p1 = 0, p2 = 0, blocks = len / 16;
        for (int blk = 0; blk < blocks; blk++)
        {
            double bestE = double.MaxValue; int bestF = 0, bestSh = 0, bq1 = 0, bq2 = 0;
            int[] bestN = null;
            for (int f = 0; f <= (blk == 0 || loop ? 0 : 1); f++)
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
            bool last = blk == blocks - 1;
            o.Add((byte)((bestSh << 4) | (bestF << 2) | (last ? (loop ? 3 : 1) : 0)));
            for (int k = 0; k < 16; k += 2) o.Add((byte)(((bestN[k] & 0xF) << 4) | (bestN[k + 1] & 0xF)));
            p1 = bq1; p2 = bq2;
        }
        return o.ToArray();
    }

    // decodes one BRR block (same rules as the DSP); returns the header byte
    public static int DecodeBlock(byte[] ram, int addr, int[] outBuf, ref int p1, ref int p2)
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
            outBuf[k] = dv; p2 = p1; p1 = dv;
        }
        return hdr;
    }

    public static List<short> DecodeBrr(byte[] ram, int addr)
    {
        var r = new List<short>(); int p1 = 0, p2 = 0; var buf = new int[16];
        while (true)
        {
            int hdr = DecodeBlock(ram, addr, buf, ref p1, ref p2);
            foreach (int v in buf) r.Add((short)v);
            addr += 9;
            if ((hdr & 1) != 0) break;
            if (r.Count > 200000) throw new Exception("BRR without end flag");
        }
        return r;
    }
}
