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

        // options: 0 random, 1 bird theme, 2-4 chiptunes, 5-8 bird themes, 9.. user tracks
        int opts = 9 + apu.Tracks.Count;
        if (opts > 32) throw new Exception("at most 23 user tracks are supported");
        var gen = new StringBuilder();
        gen.AppendLine("MUSIC_OPTS = " + opts);
        gen.AppendLine("ROM_SIZE_CODE = $" + sizeCode.ToString("X2"));
        gen.AppendLine("MusicNames:");
        var names = new List<string> { "ALEATORIA", "TEMA PASSARO", "CHIPTUNE 1", "CHIPTUNE 2", "CHIPTUNE 3", "TEMA SILVER", "TEMA SANCTO", "TEMA METAL", "TEMA BLOOD" };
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

    // fresh console; optional SRAM preset (music choice, cheat on); runs to the first WAI
    static void Boot(byte[] rom, int musicSel)
    {
        emu = new Emu(rom);
        if (musicSel >= 0)
        {
            byte[] s = { 0x46, 0x42, 0, 0, 0xFF, 0xFF, 0, (byte)musicSel, 0, 0, 1, 1, 0, 0, 0, 0, 0x20 };
            Buffer.BlockCopy(s, 0, emu.Sram, 0, s.Length);
        }
        emu.Reset();
        long n = 0;
        while (!emu.Waiting) { emu.Step(); if (++n > 50000000) throw new Exception("boot never reached WAI"); }
    }

    // simple bot: aim for the middle of the next gap
    static bool prevFlap;
    static ushort Bot()
    {
        int scroll = W16("scrollX");
        int left = (scroll + 67) & 0xFFFF;
        int p = (left >> 7) + ((left & 127) > 31 ? 1 : 0);
        int g = emu.Wram[sym["pipeGap"] + (p & 7)];
        int target = g == 0xFF ? 100 : g * 8 + W16("gapPx") - 20;
        int pix = emu.Wram[sym["birdY"] + 1];
        int vel = (short)W16("velY");
        bool flap = pix > target && vel >= 0 && !prevFlap;
        prevFlap = flap;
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

        Console.WriteLine("=== audio renders (cheat on so every theme is available) ===");
        string[] wavs = { "", "", "music_chiptune1.wav", "music_chiptune2.wav", "music_chiptune3.wav", "theme_silver.wav", "theme_sancto.wav", "theme_metal.wav", "theme_blood.wav" };
        for (int s = 2; s <= 8; s++) RenderRun(rom, s, 1250, wavs[s], apuImg);
        if (apuImg.Tracks.Count > 0) RenderRun(rom, 9, 500, "music_track01_preview.wav", apuImg);

        if (emu.Warn.Count == 0) Console.WriteLine("no timing warnings in last run");
        return 0;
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
        string[] skinNames = { "classic", "silver", "sancto", "metal", "blood" };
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
            " newUnlock=$" + W8("newUnlock").ToString("X2") + ", gapPx=" + W16("gapPx") + " speed=$" + W8("speedSub").ToString("X2"));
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

    static void RenderRun(byte[] rom, int sel, int frames, string wav, Sound.Image img)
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
        if (sel >= 9) CheckTrack(img, W8("apuImage"));
        WriteWav(Path.Combine(outDir, wav), pcm, 32000);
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
