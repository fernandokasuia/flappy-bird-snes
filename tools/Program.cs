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
            var cfg = addBlob("ApuCfg" + (k + 1), apu.Tracks[k].Cfg, apu.DirAddr + 36);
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

        int opts = 4 + apu.Tracks.Count;
        if (opts > 16) throw new Exception("at most 12 user tracks are supported");
        var gen = new StringBuilder();
        gen.AppendLine("MUSIC_OPTS = " + opts);
        gen.AppendLine("ROM_SIZE_CODE = $" + sizeCode.ToString("X2"));
        gen.AppendLine("MusicNames:");
        var names = new List<string> { "ALEATORIA", "CHIPTUNE 1", "CHIPTUNE 2", "CHIPTUNE 3" };
        for (int k = 0; k < apu.Tracks.Count; k++) names.Add("FAIXA " + (k + 1).ToString("D2"));
        foreach (var nm in names) { gen.AppendLine("    .db 13, 21, $00"); gen.AppendLine("    .str \"" + nm.PadRight(12) + "\""); }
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

    // fresh console; optional SRAM preset (music choice); runs to the first WAI
    static void Boot(byte[] rom, int musicSel)
    {
        emu = new Emu(rom);
        if (musicSel >= 0)
        {
            byte[] s = { 0x46, 0x42, 0, 0, 0xFF, 0xFF, 0, (byte)musicSel };
            Buffer.BlockCopy(s, 0, emu.Sram, 0, s.Length);
        }
        emu.Reset();
        long n = 0;
        while (!emu.Waiting) { emu.Step(); if (++n > 50000000) throw new Exception("boot never reached WAI"); }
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

        Console.WriteLine("=== gameplay run (music: random) ===");
        GameplayRun(rom);

        Console.WriteLine("=== title selector run ===");
        Boot(rom, 0);
        for (int f = 0; f < 200; f++)
        {
            emu.Joy = (ushort)(f == 30 ? 0x0200 : 0);           // LEFT: random -> last track
            emu.RunFrame();
            if (f == 20) Shot("0_title_menu.png");
            if (f == 35) Shot("0_title_menu_track.png");
        }
        Console.WriteLine("  musicSel=" + W8("musicSel") + " apuImage=" + W8("apuImage") + " song=$" + W8("song").ToString("X2") + " SRAM sel=" + emu.Sram[7]);
        CheckTrack(apuImg, W8("apuImage"));

        Console.WriteLine("=== audio renders ===");
        for (int s = 1; s <= 3; s++) RenderRun(rom, s, 1250, "music_chiptune" + s + ".wav", apuImg);
        if (apuImg.Tracks.Count > 0) RenderRun(rom, 4, 500, "music_track01_preview.wav", apuImg);

        if (emu.Warn.Count == 0) Console.WriteLine("no timing warnings in last run");
        return 0;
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
            if (a >= img.DirAddr + 36 && a < img.DirAddr + 43) { if (emu.Apu.Ram[a] != t.Cfg[a - img.DirAddr - 36]) bad++; }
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
        if (sel >= 4) CheckTrack(img, W8("apuImage"));
        WriteWav(Path.Combine(outDir, wav), pcm, 32000);
    }

    static void GameplayRun(byte[] rom)
    {
        Boot(rom, -1);
        string[] stName = { "TITLE", "READY", "PLAY", "DYING", "OVER" };
        int lastState = -1, lastScore = -1, overFrame = -1, restarts = 0, maxScore = 0, lastSong = -1, lastImg = -1;
        long maxMain = 0;
        bool prevFlap = false;
        const int botEnd = 3200;
        for (int frame = 0; frame < 4400; frame++)
        {
            int st = W8("state");
            ushort input = 0;
            if (frame >= 100 && frame < 103) input = 0x1000;          // START on title
            if (frame >= 160 && frame < 162) input = 0x0080;          // A: begin playing
            if (st == 2 && frame < botEnd)
            {
                int scroll = W16("scrollX");
                int left = (scroll + 67) & 0xFFFF;
                int p = (left >> 7) + ((left & 127) > 31 ? 1 : 0);
                int g = emu.Wram[sym["pipeGap"] + (p & 7)];
                int target = g == 0xFF ? 100 : g * 8 + 36;
                int pix = emu.Wram[sym["birdY"] + 1];
                int vel = (short)W16("velY");
                bool flap = pix > target && vel >= 0 && !prevFlap;
                if (flap) input = 0x0080;
                prevFlap = flap;
            }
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
