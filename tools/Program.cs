using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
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
            Console.WriteLine(e.StackTrace);
            return 1;
        }
    }

    public static string MusicDir(string anyPathInProject)
    {
        string dir = Path.GetDirectoryName(Path.GetFullPath(anyPathInProject));
        if (Path.GetFileName(dir) == "src") dir = Path.GetDirectoryName(dir);
        return Path.Combine(dir, "music");
    }

    static int Build(string src, string outRom)
    {
        var blobs = Gfx.Build();
        var apu = Sound.Build(MusicDir(src));
        Console.Write(Gfx.Report);

        // ---- split audio data into <=32KB chunks and place them from bank 3 on
        var chunks = new List<KeyValuePair<string, byte[]>>();
        Func<string, byte[], int, List<int[]>> addBlob = (name, bytes, dest) =>
        {
            var parts = new List<int[]>();
            for (int off = 0, i = 0; off < bytes.Length; off += 0x8000, i++)
            {
                int n = Math.Min(0x8000, bytes.Length - off);
                var part = new byte[n];
                Buffer.BlockCopy(bytes, off, part, 0, n);
                string cname = name + "_" + i;
                chunks.Add(new KeyValuePair<string, byte[]>(cname, part));
                parts.Add(new[] { dest + off, n, chunks.Count - 1 });
            }
            return parts;
        };
        var common = addBlob("ApuCommon", apu.Common, Sound.Org);
        var music = addBlob("ApuMusic", apu.Music, apu.T0);
        var lists = new List<List<int[]>>();
        lists.Add(common.Concat(music).ToList());
        for (int k = 0; k < apu.Tracks.Count; k++)
        {
            var cfg = addBlob("ApuCfg" + (k + 1), apu.Tracks[k].Cfg, apu.DirAddr + Sound.TrackDirOff);
            var trk = addBlob("ApuTrk" + (k + 1), apu.Tracks[k].Data, apu.T0);
            lists.Add(common.Concat(cfg).Concat(trk).ToList());
        }
        int bank = 3, used = 0;
        var placeAt = new int[chunks.Count];
        var data = new StringBuilder();
        data.AppendLine(".bank " + bank);
        for (int i = 0; i < chunks.Count; i++)
        {
            int n = chunks[i].Value.Length;
            if (used + n > 0x8000) { bank++; used = 0; data.AppendLine(".bank " + bank); }
            placeAt[i] = bank;
            data.AppendLine(chunks[i].Key + ":");
            data.AppendLine("    .blob " + chunks[i].Key);
            blobs[chunks[i].Key] = chunks[i].Value;
            used += n;
        }
        int banks = 4;
        while (banks < bank + 1) banks *= 2;
        int sizeCode = (int)Math.Round(Math.Log(banks * 32, 2));

        // options: 0 random, 1 bird theme, 2-4 chiptunes, 5-13 bird themes, 14.. user tracks
        const int firstTrack = 14;
        int opts = firstTrack + apu.Tracks.Count;
        if (opts > 32) throw new Exception("at most " + (32 - firstTrack) + " user tracks are supported");
        var gen = new StringBuilder();
        gen.AppendLine("MUSIC_OPTS = " + opts);
        gen.AppendLine("FIRST_TRACK = " + firstTrack);
        gen.AppendLine("ROM_SIZE_CODE = $" + sizeCode.ToString("X2"));
        gen.AppendLine("MusicNames:");
        var names = new List<string> { "ALEATORIA", "TEMA PASSARO", "CHIPTUNE 1", "CHIPTUNE 2", "CHIPTUNE 3", "TEMA SILVER", "TEMA SANCTO", "TEMA METAL", "TEMA BLOOD",
            "TEMA BRONZE", "TEMA GOLD", "TEMA FIRE", "TEMA ICE", "TEMA OMEGA" };
        for (int k = 0; k < apu.Tracks.Count; k++) names.Add("FAIXA " + (k + 1).ToString("D2"));
        foreach (var nm in names) { gen.AppendLine("    .db 17, 14, $10"); gen.AppendLine("    .str \"" + nm.PadRight(12) + "\""); }
        gen.AppendLine("ApuLists:");
        for (int i = 0; i < lists.Count; i++) gen.AppendLine("    .dw ApuList" + i);
        for (int i = 0; i < lists.Count; i++)
        {
            gen.AppendLine("ApuList" + i + ":");
            foreach (var e in lists[i])
            {
                gen.AppendLine("    .dw $" + e[0].ToString("X4") + ", $" + e[1].ToString("X4"));
                gen.AppendLine("    .dl " + chunks[e[2]].Key);
            }
            gen.AppendLine("    .dw $0200, $0000");
        }

        var lines = new List<string>();
        foreach (var l in File.ReadAllLines(src))
        {
            if (l.Trim() == ";@APU_LISTS@") lines.AddRange(gen.ToString().Split('\n').Select(x => x.TrimEnd('\r')));
            else if (l.Trim() == ";@APU_DATA@") lines.AddRange(data.ToString().Split('\n').Select(x => x.TrimEnd('\r')));
            else lines.Add(l);
        }

        var asm = new Assembler(banks * 0x8000, blobs);
        if (!asm.Assemble(lines.ToArray()))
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
        Console.WriteLine("bank 0 code: " + (asm.Sym["ZeroByte"] - 0x8000) + "+ bytes, banks 1-2 graphics, banks 3-" + bank + " audio");
        foreach (var t in apu.Tracks)
            Console.WriteLine("  " + t.File + ": " + t.Data.Length + " of " + t.OrigLen + " BRR bytes kept (" + (100.0 * t.Data.Length / t.OrigLen).ToString("F0") + "%, ~" +
                (t.Data.Length / 9 * 16 / (32000.0 * t.Pitch / 4096)).ToString("F1") + " s loop)");
        Console.WriteLine("checksum $" + sum.ToString("X4") + ", ROM " + rom.Length + " bytes (" + (rom.Length / 1024) + " KB) -> " + outRom);
        return 0;
    }
}

public static class Tester
{
    static Dictionary<string, int> sym;
    static Emu emu;
    static string outDir;

    static int W8(string n) { return emu.Wram[sym[n]]; }
    static int W16(string n) { return emu.Wram[sym[n]] | (emu.Wram[sym[n] + 1] << 8); }
    // player context variable: player 1 is live in the direct page at the end of a frame, player 2 is in ctxP2
    static int PA(int p, string n) { return p == 0 ? sym[n] : sym["ctxP2"] + sym[n] - sym["CTX"]; }
    static int P8(int p, string n) { return emu.Wram[PA(p, n)]; }
    static int P16(int p, string n) { return emu.Wram[PA(p, n)] | (emu.Wram[PA(p, n) + 1] << 8); }
    static int fails;
    static void Check(bool ok, string what)
    {
        Console.WriteLine("  " + (ok ? "PASS " : "FAIL ") + what);
        if (!ok) fails++;
    }

    static void Shot(string name)
    {
        using (var bmp = emu.Render(2)) bmp.Save(Path.Combine(outDir, name), ImageFormat.Png);
        Console.WriteLine("  screenshot " + name);
    }

    static void WriteWav(string path, IList<short> s, int rate)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + s.Count * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(s.Count * 2);
            foreach (short v in s) w.Write(v);
        }
    }

    // fresh console; optional SRAM preset (music choice, cheat on, OMEGA unlocked); runs to the first WAI
    static void Boot(byte[] rom, int musicSel, int skinSel = 0)
    {
        emu = new Emu(rom);
        if (musicSel >= 0)
        {
            byte[] s = { 0x46, 0x42, 0, 0, 0xFF, 0xFF, 0, (byte)musicSel, 0, (byte)skinSel, 1, 1, 0, 0, 0, 0, 0x30, 0, 1, 0 };
            Buffer.BlockCopy(s, 0, emu.Sram, 0, s.Length);
        }
        emu.Reset();
        long n = 0;
        while (!emu.Waiting) { emu.Step(); if (++n > 50000000) throw new Exception("boot never reached WAI"); }
    }

    // simple bot: aim for the middle of the next gap (pl = player)
    static bool[] prevFlap = new bool[2];
    static ushort Bot(int pl = 0)
    {
        bool two = W8("twoP") != 0;
        int scroll = P16(pl, "scrollX");
        int left = (scroll + 67) & 0xFFFF;
        int p = (left >> 7) + ((left & 127) > 31 ? 1 : 0);
        int g = emu.Wram[PA(pl, "pipeGap") + (p & 7)];
        int target = g == 0xFF ? (two ? 150 : 100) : g * 8 + W16("gapPx") - (two ? 18 : 20);
        int pix = emu.Wram[PA(pl, "birdY") + 1];
        int vel = (short)P16(pl, "velY");
        bool flap = pix > target && vel >= 0 && !prevFlap[pl];
        prevFlap[pl] = flap;
        return (ushort)(flap ? 0x0080 : 0);
    }

    public static int Run(string romPath, string symPath, string dir)
    {
        outDir = dir;
        byte[] rom = File.ReadAllBytes(romPath);
        sym = new Dictionary<string, int>();
        foreach (var line in File.ReadAllLines(symPath))
        {
            int eq = line.IndexOf('=');
            if (eq > 0) sym[line.Substring(0, eq)] = Convert.ToInt32(line.Substring(eq + 1), 16);
        }
        Directory.CreateDirectory(outDir);
        var apuImg = Sound.Build(Program.MusicDir(romPath));

        Console.WriteLine("=== gameplay run (first boot, medium, music random) ===");
        GameplayRun(rom);

        Console.WriteLine("=== menu run (secret code, birds, hard, 100 points) ===");
        MenuRun(rom);

        BirdSheet(Path.Combine(outDir, "birds_sheet.png"));

        Console.WriteLine("=== OMEGA BIRD (secret code, three lives) ===");
        OmegaRun(rom);

        Console.WriteLine("=== SELECT menu (reset, difficulty, main menu) ===");
        SelectRun(rom);

        Console.WriteLine("=== 2 players (split screen) ===");
        TwoPlayerRun(rom);

        Console.WriteLine("=== player 2 joins a 1-player game ===");
        JoinRun(rom);

        Console.WriteLine("=== audio renders (cheat + OMEGA on so every theme is available) ===");
        string[] wavs = { "", "", "music_chiptune1.wav", "music_chiptune2.wav", "music_chiptune3.wav", "theme_silver.wav", "theme_sancto.wav", "theme_metal.wav", "theme_blood.wav",
            "theme_bronze.wav", "theme_gold.wav", "theme_fire.wav", "theme_ice.wav", "theme_omega.wav" };
        var songs = new HashSet<int>();
        for (int s = 2; s <= 13; s++) songs.Add(RenderRun(rom, s, 1250, wavs[s], apuImg));
        Check(songs.Count == 12, "12 different songs play for options 2-13 (got " + songs.Count + ")");
        Console.WriteLine("  bird theme option follows the bird:");
        for (int k = 0; k <= 9; k++)
        {
            Boot(rom, 1, k);
            for (int f = 0; f < 30; f++) { emu.Joy = 0; emu.RunFrame(); }
            int expect = k == 0 ? 1 : k + 3;
            Check(W8("song") == expect, "bird " + k + " plays song " + W8("song") + " (expected " + expect + ")");
        }
        if (apuImg.Tracks.Count > 0) RenderRun(rom, 14, 500, "music_track01_preview.wav", apuImg);

        if (emu.Warn.Count == 0) Console.WriteLine("no timing warnings in last run");
        Console.WriteLine(fails == 0 ? "ALL CHECKS PASSED" : fails + " CHECK(S) FAILED");
        return fails == 0 ? 0 : 1;
    }

    // runs frames with the given input; stops early when 'until' is true
    static int Run(int frames, Func<int, ushort> pad1, Func<int, ushort> pad2 = null, Func<bool> until = null)
    {
        for (int f = 0; f < frames; f++)
        {
            emu.Joy = pad1 == null ? (ushort)0 : pad1(f);
            emu.Joy2 = pad2 == null ? (ushort)0 : pad2(f);
            emu.RunFrame();
            if (until != null && until()) return f;
        }
        return -1;
    }

    static void Tap(ushort b, ushort b2 = 0) { emu.Joy = b; emu.Joy2 = b2; emu.RunFrame(); emu.Joy = 0; emu.Joy2 = 0; for (int i = 0; i < 3; i++) emu.RunFrame(); }

    // every bird, wing frames of the level pose, from the ROM's own sprite data and palettes
    static void BirdSheet(string path)
    {
        var blobs = Gfx.Build();
        byte[] t = blobs["sprtiles"], pal = blobs["skinpal"];
        int sc = 5, n = t.Length / 2048;
        using (var bmp = new System.Drawing.Bitmap(n * 18 * sc, 3 * 18 * sc))
        {
            using (var g = System.Drawing.Graphics.FromImage(bmp)) g.Clear(System.Drawing.Color.FromArgb(78, 192, 202));
            for (int k = 0; k < n; k++)
                for (int w = 0; w < 3; w++)
                {
                    int frame = 3 + w, tile = (frame % 8) * 2 + (frame / 8) * 32;
                    for (int y = 0; y < 16; y++)
                        for (int x = 0; x < 16; x++)
                        {
                            int tn = tile + (y >> 3) * 16 + (x >> 3), a = k * 2048 + tn * 32, py = y & 7, bit = 7 - (x & 7);
                            int c = ((t[a + py * 2] >> bit) & 1) | (((t[a + py * 2 + 1] >> bit) & 1) << 1) | (((t[a + 16 + py * 2] >> bit) & 1) << 2) | (((t[a + 16 + py * 2 + 1] >> bit) & 1) << 3);
                            if (c == 0) continue;
                            int rgb = pal[k * 32 + c * 2] | (pal[k * 32 + c * 2 + 1] << 8);
                            var col = System.Drawing.Color.FromArgb((rgb & 31) * 255 / 31, ((rgb >> 5) & 31) * 255 / 31, ((rgb >> 10) & 31) * 255 / 31);
                            for (int dy = 0; dy < sc; dy++) for (int dx = 0; dx < sc; dx++) bmp.SetPixel((k * 18 + 1 + x) * sc + dx, (w * 18 + 1 + y) * sc + dy, col);
                        }
                }
            bmp.Save(path, ImageFormat.Png);
        }
        Console.WriteLine("  bird sheet " + Path.GetFileName(path));
    }

    static void OmegaRun(byte[] rom)
    {
        Boot(rom, -1);
        Run(20, null);
        // the conventional code unlocks every bird except OMEGA
        foreach (ushort b in new ushort[] { 0x0800, 0x0800, 0x0400, 0x0400, 0x0200, 0x0100, 0x0200, 0x0100, 0x8000, 0x0080 }) Tap(b);
        Check(W8("cheatOn") == 1 && W8("omegaOn") == 0, "cheat code: cheatOn=" + W8("cheatOn") + ", OMEGA still locked (omegaOn=" + W8("omegaOn") + ")");
        Tap(0x0800); Tap(0x0800);                                     // cursor up to PASSARO
        int maxSkin = 0;
        var seen = new HashSet<int>();
        for (int i = 0; i < 12; i++) { Tap(0x0100); seen.Add(P8(0, "skin")); maxSkin = Math.Max(maxSkin, P8(0, "skin")); }
        Check(seen.Count == 9 && !seen.Contains(9), "cheat on: cycling birds shows " + seen.Count + " birds, never OMEGA (max " + maxSkin + ")");
        Check(emu.Sram[18] == 0, "SRAM: OMEGA not saved as unlocked");
        Shot("o1_menu_cheat_no_omega.png");
        // wrong order does not unlock it
        foreach (ushort b in new ushort[] { 0x0200, 0x4000, 0x0200, 0x4000 }) Tap(b);
        Check(W8("omegaOn") == 0, "LEFT Y LEFT Y does not unlock OMEGA");
        foreach (ushort b in new ushort[] { 0x0200, 0x0200, 0x4000, 0x4000 }) Tap(b);
        Check(W8("omegaOn") == 1 && P8(0, "skin") == 9 && emu.Sram[18] == 1, "LEFT LEFT Y Y: omegaOn=" + W8("omegaOn") + " skin=" + P8(0, "skin") + " SRAM=" + emu.Sram[18]);
        Run(4, null);
        Shot("o2_menu_omega_unlocked.png");
        // play without flapping: three deaths before GAME OVER
        Tap(0x1000);
        Check(P8(0, "state") == 1 && P8(0, "lives") == 3, "OMEGA starts with 3 lives (lives=" + P8(0, "lives") + ")");
        Tap(0x0080);
        int respawns = 0, last = P8(0, "state"), livesAtOver = -1, scoreKept = -1;
        bool shotR = false, shotP = false;
        for (int f = 0; f < 3000; f++)
        {
            int st = P8(0, "state");
            ushort input = 0;
            if (st == 1 && f % 40 == 0) input = 0x0080;               // flap to leave GET READY
            else if (st == 2 && respawns == 0 && P16(0, "score") < 3) input = Bot();   // score a little, then crash
            emu.Joy = input; emu.RunFrame();
            st = P8(0, "state");
            if (st == 2 && !shotP && P16(0, "score") >= 2) { Shot("o3_play_omega.png"); shotP = true; }
            if (st != last)
            {
                if (st == 5) { respawns++; if (respawns == 1) scoreKept = P16(0, "score"); }
                if (st == 2 && respawns == 1 && scoreKept >= 0) Check(P16(0, "score") == scoreKept, "score kept after respawn (" + P16(0, "score") + ")");
                if (st == 4) { livesAtOver = P8(0, "lives"); break; }
                last = st;
            }
            if (st == 5 && !shotR && P8(0, "timer") == 60) { Shot("o4_life_lost.png"); shotR = true; }
        }
        Check(respawns == 2 && livesAtOver == 1, "OMEGA: " + respawns + " respawns before GAME OVER");
        Run(80, null);
        Shot("o5_omega_gameover.png");
        // a normal bird has a single life
        Boot(rom, -1);
        Run(20, null);
        Tap(0x1000);
        Check(P8(0, "lives") == 1, "classic bird has 1 life");
        Tap(0x0080);
        int over = Run(800, null, null, () => P8(0, "state") == 4 || P8(0, "state") == 5);
        Check(over >= 0 && P8(0, "state") == 4, "classic bird: first death is GAME OVER");
        foreach (var w in emu.Warn) Console.WriteLine("WARNING: " + w);
    }

    static void SelectRun(byte[] rom)
    {
        Boot(rom, -1);
        Run(20, null);
        Tap(0x2000);
        Check(P8(0, "state") == 0, "SELECT on the title screen does nothing");
        Tap(0x1000);
        Tap(0x0080);
        Run(200, f => Bot());
        int sc = P16(0, "scrollX"), score = P16(0, "score");
        emu.Joy = 0x2000; emu.RunFrame();
        Run(30, null);
        Check(P16(0, "scrollX") == sc + 1 || P16(0, "scrollX") == sc || P16(0, "scrollX") == sc + 2, "game frozen while the menu is open (scroll " + sc + " -> " + P16(0, "scrollX") + ")");
        Shot("s1_select_menu.png");
        Tap(0x0400);                                                  // DIFICULDADE
        Tap(0x0100);                                                  // medium -> hard
        Shot("s2_select_difficulty.png");
        Check(W8("diff") == 2, "difficulty changed in the menu (diff=" + W8("diff") + ")");
        Tap(0x8000);                                                  // B closes: new difficulty restarts the match
        Run(40, null);
        Check(P8(0, "state") == 1 && W8("speedSub") == 0xC0, "closing with a new difficulty restarts on hard (state=" + P8(0, "state") + ")");
        Tap(0x0080);
        Run(100, f => Bot());
        Tap(0x2000);
        Tap(0x0080);                                                  // RESETAR
        Run(40, null);
        Check(P8(0, "state") == 1, "RESETAR restarts the match");
        Tap(0x2000);
        Tap(0x0800);                                                  // up wraps to MENU PRINCIPAL
        Tap(0x0080);
        Run(40, null);
        Check(P8(0, "state") == 0, "MENU PRINCIPAL returns to the title screen");
        Shot("s3_back_to_title.png");
        Tap(0x1000);
        Tap(0x0080);
        Run(60, f => Bot());
        Tap(0x2000);
        Tap(0x2000);                                                  // SELECT again closes, nothing changes
        Check(P8(0, "state") == 2, "SELECT again just closes the menu (state=" + P8(0, "state") + ")");
        Tap(0x1000);
        Check(P8(0, "state") == 2, "START still pauses the game");
        Tap(0x1000);
        foreach (var w in emu.Warn) Console.WriteLine("WARNING: " + w);
    }

    static void TwoPlayerRun(byte[] rom)
    {
        Boot(rom, 2);                                                 // cheat on: every bird to choose from
        Run(20, null);
        Tap(0, 0x1000);                                               // START on controller 2
        Run(40, null);                                                // fade out + fade in
        Check(W8("twoP") == 1 && P8(0, "state") == 1 && P8(1, "state") == 1 && P8(1, "player") == 1, "START on controller 2: split screen, both on GET READY");
        Check(P8(1, "skin") != P8(0, "skin"), "player 2 gets a different bird (" + P8(0, "skin") + " / " + P8(1, "skin") + ")");
        Check(emu.Oam[4] == 64 + 0 || emu.Oam[5] < 224, "player 2 bird sprite on screen (y=" + emu.Oam[5] + ")");
        Shot("t1_ready.png");
        Tap(0, 0x0100);                                               // player 2 picks a bird
        Tap(0, 0x0100);
        int p2skin = P8(1, "skin");
        Check(W8("p2Skin") == p2skin && P8(0, "skin") == 0, "player 2 changed only its own bird (skin " + p2skin + ")");
        Tap(0x0080);                                                  // player 1 starts alone
        Run(30, f => Bot(0));
        Check(P8(0, "state") == 2 && P8(1, "state") == 1, "player 1 plays while player 2 waits");
        Tap(0, 0x0080);
        int maxDma = 0, p1Over = -1, p2StateAtP1Over = -1, scoreP2AtP1Over = -1, p2ScrollAtP1Over = -1;
        long maxIns = 0;
        bool shot = false;
        for (int f = 0; f < 2600; f++)
        {
            ushort a = 0, b = 0;
            if (P8(0, "state") == 2 && f < 900) a = Bot(0);
            if (P8(1, "state") == 2) b = Bot(1);
            emu.Joy = a; emu.Joy2 = b;
            long ins = emu.RunFrame();
            if (ins > maxIns) maxIns = ins;
            if (!shot && P16(0, "score") >= 3 && P16(1, "score") >= 3) { Shot("t2_split_play.png"); shot = true; }
            if (p1Over < 0 && P8(0, "state") == 4) { p1Over = f; p2StateAtP1Over = P8(1, "state"); scoreP2AtP1Over = P16(1, "score"); p2ScrollAtP1Over = P16(1, "scrollX"); }
            if (p1Over >= 0 && f == p1Over + 80) Shot("t3_p1_over_p2_playing.png");
            if (p1Over >= 0 && f == p1Over + 100) { emu.Joy = 0x0080; emu.RunFrame(); }
            if (p1Over >= 0 && f == p1Over + 140) break;
        }
        Check(p1Over >= 0 && p2StateAtP1Over == 2, "player 1 game over while player 2 keeps playing (P2 state " + p2StateAtP1Over + ", score " + scoreP2AtP1Over + ")");
        Check(P16(1, "score") >= scoreP2AtP1Over && P8(1, "state") != 1 && P16(1, "scrollX") >= p2ScrollAtP1Over,
            "player 2 unaffected by player 1's restart (P2 score " + P16(1, "score") + ", state " + P8(1, "state") + ", scroll " + p2ScrollAtP1Over + " -> " + P16(1, "scrollX") + ")");
        Check(P8(0, "state") == 1, "player 1 restarts its own half (state " + P8(0, "state") + ")");
        Shot("t4_p1_restarted.png");
        Console.WriteLine("  max DMA bytes in one NMI: " + emu.MaxDmaBytesNmi + ", max instructions per frame: " + maxIns);
        Check(emu.MaxDmaBytesNmi <= 5000, "vblank DMA budget");
        // pause, SELECT menu and back to the title from 2-player mode
        Tap(0, 0x1000);
        Shot("t5_paused.png");
        Tap(0x1000);
        Tap(0, 0x2000);
        Shot("t6_select_2p.png");
        Tap(0, 0x0800);
        Tap(0, 0x0080);
        Run(40, null);
        Check(W8("twoP") == 0 && P8(0, "state") == 0, "MENU PRINCIPAL leaves 2-player mode");
        Shot("t7_title_after_2p.png");
        Tap(0x1000); Tap(0x0080);
        Run(120, f => Bot(0));
        Check(P8(0, "state") == 2 && W8("twoP") == 0, "1-player game works after 2-player mode");
        foreach (var w in emu.Warn) Console.WriteLine("WARNING: " + w);
        if (emu.Warn.Count == 0) Console.WriteLine("  no timing warnings");
    }

    static void JoinRun(byte[] rom)
    {
        Boot(rom, -1);
        Run(20, null);
        Tap(0x1000); Tap(0x0080);
        Run(150, f => Bot(0));
        Tap(0, 0x1000);
        Run(40, null);
        Check(W8("twoP") == 1 && P8(0, "state") == 1 && P8(1, "state") == 1, "START on controller 2 during a game switches to 2 players");
        Tap(0x0080, 0x0080);
        Run(300, f => Bot(0), f => Bot(1));
        Check(P8(0, "state") == 2 && P8(1, "state") == 2, "both players playing at the same time");
        Shot("j1_join_split.png");
        foreach (var w in emu.Warn) Console.WriteLine("WARNING: " + w);

        // OMEGA BIRD in a 2-player game: its lives work per half
        Boot(rom, 2, 9);
        Run(20, null);
        Tap(0, 0x1000);
        Run(40, null);
        Check(P8(0, "skin") == 9 && P8(0, "lives") == 3 && P8(1, "lives") == 1, "2 players: OMEGA has 3 lives, player 2's bird has 1");
        Tap(0x0080, 0x0080);
        int resp = 0, last = 2, p2min = 99;
        bool shot = false;
        for (int f = 0; f < 2500 && P8(0, "state") != 4; f++)
        {
            int st = P8(0, "state");
            emu.Joy = (ushort)(st == 1 && f % 30 == 0 ? 0x0080 : 0);
            emu.Joy2 = P8(1, "state") == 2 ? Bot(1) : (ushort)0;
            emu.RunFrame();
            st = P8(0, "state");
            if (st != last) { if (st == 5) resp++; last = st; }
            if (st == 5 && !shot) { Run(10, null, f2 => Bot(1)); Shot("j2_omega_life_lost_2p.png"); shot = true; }
            if (resp > 0) p2min = Math.Min(p2min, P8(1, "state"));
        }
        Check(resp == 2 && P8(0, "state") == 4, "2 players: OMEGA respawned " + resp + " times, then GAME OVER");
        Check(p2min != 1, "player 2 never sent back to GET READY by player 1's respawns");
        foreach (var w in emu.Warn) Console.WriteLine("WARNING: " + w);
    }

    static void MenuRun(byte[] rom)
    {
        Boot(rom, -1);
        ushort[] code = { 0x0800, 0x0800, 0x0400, 0x0400, 0x0200, 0x0100, 0x0200, 0x0100, 0x8000, 0x0080 };
        var script = new Dictionary<int, ushort>();
        for (int i = 0; i < 10; i++) script[30 + i * 4] = code[i];
        int[] downs = { 90, 94, 98, 102 }; foreach (int f in downs) script[f] = 0x0400;   // to TRAPACA
        script[110] = 0x0080;                                                               // cheat off
        script[120] = 0x0080;                                                               // cheat on again
        script[130] = 0x0800;                                                               // up to PASSARO
        script[140] = 0x0100; script[160] = 0x0100; script[180] = 0x0100; script[200] = 0x0100;
        script[220] = 0x0200;                                                               // back to METAL
        script[230] = 0x0800; script[240] = 0x0100;                                         // DIFICULDADE -> hard
        script[260] = 0x1000;                                                               // START
        script[280] = 0x0080;                                                               // first flap
        string[] skinNames = { "classic", "silver", "sancto", "metal", "blood", "bronze", "gold", "fire", "ice", "omega" };
        int congratsAt = -1, overAt = -1;
        for (int f = 0; f < 3000; f++)
        {
            int st = W8("state");
            ushort input = 0;
            if (script.ContainsKey(f)) input = script[f];
            else if (st == 2 && f < 1800) input = Bot();
            emu.Joy = input;
            emu.RunFrame();
            if (f == 20) Shot("m1_menu.png");
            if (f == 80) { Shot("m2_menu_cheat.png"); Console.WriteLine("  after code: cheatOn=" + W8("cheatOn") + " menuItems=" + W8("menuItems") + " SRAM cheat=" + emu.Sram[11]); }
            if (f == 116) { Shot("m3_cheat_off.png"); Console.WriteLine("  cheat off: cheatOn=" + W8("cheatOn") + " skin=" + W8("skin")); }
            if (f == 150 || f == 170 || f == 190 || f == 210) Shot("m4_bird_" + skinNames[W8("skin")] + ".png");
            if (f == 250) { Shot("m5_menu_final.png"); Console.WriteLine("  menu: skin=" + skinNames[W8("skin")] + " diff=" + W8("diff") + " cheat=" + W8("cheatOn")); }
            if (f == 282) { emu.Wram[sym["score"]] = 99; emu.Wram[sym["score"] + 1] = 0; emu.Wram[sym["hundredCnt"]] = 99; }
            if (congratsAt < 0 && W8("msgTimer") > 0) { congratsAt = f; Console.WriteLine("  frame " + f + ": congratulations shown at score " + W16("score") + " (state " + W8("state") + ")"); }
            if (congratsAt >= 0 && f == congratsAt + 8) Shot("m6_congrats_metal_hard.png");
            if (congratsAt >= 0 && f == congratsAt + 160) Console.WriteLine("  msgTimer after 160 frames: " + W8("msgTimer") + ", state " + W8("state") + " (game kept running)");
            if (overAt < 0 && W8("state") == 4) overAt = f;
            if (overAt >= 0 && f == overAt + 60) { Shot("m7_gameover_unlock.png"); break; }
        }
        Console.WriteLine("  final score " + W16("score") + ", best(hard) SRAM=" + (emu.Sram[14] | (emu.Sram[15] << 8)) + ", unlocked=$" + emu.Sram[8].ToString("X2") +
            " newUnlock=" + W8("newUnlock") + ", gapPx=" + W16("gapPx") + " speed=$" + W8("speedSub").ToString("X2"));
        foreach (var w in emu.Warn) Console.WriteLine("WARNING: " + w);
    }

    static void CheckTrack(Sound.Image img, int image)
    {
        if (image < 1 || image > img.Tracks.Count) { Console.WriteLine("  (no track loaded)"); return; }
        var t = img.Tracks[image - 1];
        int bad = 0;
        for (int i = 0; i < t.Data.Length; i++) if (emu.Apu.Ram[img.T0 + i] != t.Data[i]) bad++;
        for (int i = 0; i < img.Common.Length; i++)
        {
            int a = Sound.Org + i;
            if (a >= img.DirAddr + Sound.TrackDirOff && a < img.DirAddr + Sound.TrackDirOff + 7) { if (emu.Apu.Ram[a] != t.Cfg[a - img.DirAddr - Sound.TrackDirOff]) bad++; }
            else if (emu.Apu.Ram[a] != img.Common[i]) bad++;
        }
        Console.WriteLine("  ARAM check for track " + image + ": " + (bad == 0 ? "OK" : bad + " bytes differ") + ", voice 7 pitch=$" +
            (emu.Apu.Dsp[0x72] | (emu.Apu.Dsp[0x73] << 8)).ToString("X4") + " srcn=" + emu.Apu.Dsp[0x74] + ", key-ons of voice 7: " + emu.Apu.Kon.Count(k => (k & 0x80) != 0));
    }

    static int RenderRun(byte[] rom, int sel, int frames, string wav, Sound.Image img)
    {
        Boot(rom, sel);
        for (int f = 0; f < frames; f++) { emu.Joy = 0; emu.RunFrame(); }
        var pcm = DspRender.Render(emu.Apu.Ram, emu.Apu.DspLog, emu.Apu.Cycles);
        double peak = 0, rms = 0;
        foreach (short v in pcm) { peak = Math.Max(peak, Math.Abs((int)v)); rms += (double)v * v; }
        rms = Math.Sqrt(rms / Math.Max(1, pcm.Length));
        var kc = new int[8];
        foreach (int k in emu.Apu.Kon) for (int v = 0; v < 8; v++) if ((k & (1 << v)) != 0) kc[v]++;
        Console.WriteLine("  sel " + sel + ": " + wav + " " + (pcm.Length / 32000.0).ToString("F1") + " s, peak " + peak + ", rms " + rms.ToString("F0") +
            ", key-ons per voice [" + string.Join(",", kc) + "], song=$" + W8("song").ToString("X2"));
        if (sel >= 14) CheckTrack(img, W8("apuImage"));
        WriteWav(Path.Combine(outDir, wav), pcm, 32000);
        return W8("song");
    }

    static void GameplayRun(byte[] rom)
    {
        Boot(rom, -1);
        string[] stName = { "TITLE", "READY", "PLAY", "DYING", "OVER" };
        int lastState = -1, lastScore = -1, overFrame = -1, restarts = 0, maxScore = 0, lastSong = -1, lastImg = -1;
        long maxMain = 0;
        const int botEnd = 3200;
        for (int frame = 0; frame < 4400; frame++)
        {
            int st = W8("state");
            ushort input = 0;
            if (frame >= 100 && frame < 103) input = 0x1000;          // START on title
            if (frame >= 160 && frame < 162) input = 0x0080;          // A: begin playing
            if (st == 2 && frame < botEnd) input = Bot();
            if (frame == 900) input = 0x1000;                          // pause
            if (frame == 960) input = 0x1000;                          // unpause
            if (st == 4 && overFrame >= 0 && frame == overFrame + 100 && restarts == 0) input = 0x0080;
            if (st == 1 && restarts == 1 && overFrame >= 0 && frame == overFrame + 260) input = 0x0080;
            emu.Joy = input;
            long ins = emu.RunFrame();
            long main = ins - emu.NmiInstr;
            if (main > maxMain && st == 2) maxMain = main;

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
            if (W8("curMusic") != lastSong || W8("apuImage") != lastImg)
            {
                lastSong = W8("curMusic"); lastImg = W8("apuImage");
                Console.WriteLine("frame " + frame + ": music " + lastSong + " (image " + lastImg + ", port2 $" + W8("song").ToString("X2") + ")");
            }
            if (score != lastScore && score % 10 == 0 && score > 0) Console.WriteLine("frame " + frame + ": score " + score);
            lastScore = score;

            if (frame == 80) Shot("1_title.png");
            if (frame == 140) Shot("2_ready.png");
            if (frame == 400) Shot("3_play.png");
            if (frame == 930) Shot("5_paused.png");
            if (frame == 1500) Shot("6_play.png");
            if (overFrame >= 0 && frame == overFrame + 80 && restarts == 0) Shot("8_gameover.png");
            if (restarts == 1 && overFrame >= 0 && frame == overFrame + 240) Shot("9_ready_again.png");
        }
        Console.WriteLine("max score reached: " + maxScore + ", best in WRAM: " + W16("best") + ", SRAM: " + BitConverter.ToString(emu.Sram, 0, 8));
        foreach (var l in emu.Apu.Log) Console.WriteLine("APU " + l);
        var kc = new int[8];
        foreach (int k in emu.Apu.Kon) for (int v = 0; v < 8; v++) if ((k & (1 << v)) != 0) kc[v]++;
        Console.WriteLine("key-ons per voice: flap=" + kc[0] + " point=" + kc[1] + " hit=" + kc[2] + " music=[" + kc[3] + "," + kc[4] + "," + kc[5] + "," + kc[6] + "," + kc[7] + "]");
        Console.WriteLine("max DMA bytes in one NMI: " + emu.MaxDmaBytesNmi + ", max NMI instructions: " + emu.MaxNmiInstr + ", max play-frame instructions: " + maxMain);
        if (emu.Warn.Count == 0) Console.WriteLine("no timing warnings");
        foreach (var w in emu.Warn) Console.WriteLine("WARNING: " + w);
    }
}
