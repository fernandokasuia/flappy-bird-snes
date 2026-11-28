using System;
using System.Collections.Generic;
using System.Text;

// Generates all graphics (tiles, maps, palette) as binary blobs for the assembler
public static class Gfx
{
    public static string Report = "";

    static ushort C(int r, int g, int b) { return (ushort)((r >> 3) | ((g >> 3) << 5) | ((b >> 3) << 10)); }

    public static Dictionary<string, byte[]> Build()
    {
        var blobs = new Dictionary<string, byte[]>();
        blobs["palette"] = Palette();
        blobs["bg1tiles"] = Bg1Tiles();
        blobs["bg1map"] = Bg1Map();
        byte[] t2, m2;
        Bg2(out t2, out m2);
        blobs["bg2tiles"] = t2;
        blobs["bg2map"] = m2;
        blobs["bg3tiles"] = Bg3Tiles();
        blobs["sprtiles"] = SprTiles();
        blobs["skinpal"] = SkinPal();
        return blobs;
    }

    static byte[] Words(ushort[] w)
    {
        var b = new byte[w.Length * 2];
        for (int i = 0; i < w.Length; i++) { b[2 * i] = (byte)w[i]; b[2 * i + 1] = (byte)(w[i] >> 8); }
        return b;
    }

    static byte[] Concat(List<byte[]> l)
    {
        int n = 0; foreach (var b in l) n += b.Length;
        var r = new byte[n]; int p = 0;
        foreach (var b in l) { Buffer.BlockCopy(b, 0, r, p, b.Length); p += b.Length; }
        return r;
    }

    public static byte[] Tile4(int[,] img, int x0, int y0)
    {
        byte[] t = new byte[32];
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
            {
                int c = img[y0 + y, x0 + x]; int bit = 0x80 >> x;
                if ((c & 1) != 0) t[y * 2] |= (byte)bit;
                if ((c & 2) != 0) t[y * 2 + 1] |= (byte)bit;
                if ((c & 4) != 0) t[16 + y * 2] |= (byte)bit;
                if ((c & 8) != 0) t[16 + y * 2 + 1] |= (byte)bit;
            }
        return t;
    }

    public static byte[] Tile2(int[,] img, int x0, int y0)
    {
        byte[] t = new byte[16];
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
            {
                int c = img[y0 + y, x0 + x]; int bit = 0x80 >> x;
                if ((c & 1) != 0) t[y * 2] |= (byte)bit;
                if ((c & 2) != 0) t[y * 2 + 1] |= (byte)bit;
            }
        return t;
    }

    // ------------------------------------------------------------ palette
    static byte[] Palette()
    {
        var p = new ushort[256];
        p[0] = C(78, 192, 202);                                              // sky (backdrop)
        // BG3 text palettes (2bpp): pal0 white, pal1 panel, pal2 orange, pal3 green
        p[1] = C(255, 255, 255); p[2] = C(84, 56, 71); p[3] = C(84, 56, 71);
        p[5] = C(222, 216, 149); p[6] = C(196, 160, 98); p[7] = C(84, 56, 71);
        p[9] = C(250, 140, 40); p[10] = C(255, 255, 255); p[11] = C(84, 56, 71);
        p[13] = C(110, 210, 70); p[14] = C(255, 255, 255); p[15] = C(84, 56, 71);
        // BG3 pal4: dark text with a white shadow, pal5: red text (readable over clouds); 4bpp palette 1 is unused
        p[17] = C(52, 36, 56); p[18] = C(255, 255, 255); p[19] = C(255, 255, 255);
        p[21] = C(206, 44, 20); p[22] = C(255, 255, 255); p[23] = C(255, 255, 255);
        // BG2 background (pal 2)
        p[33] = C(233, 252, 217); p[34] = C(206, 240, 214); p[35] = C(190, 228, 200); p[36] = C(156, 208, 176);
        p[37] = C(222, 244, 228); p[38] = C(120, 214, 104); p[39] = C(88, 190, 82); p[40] = C(66, 158, 70);
        // BG1 pipes (pal 3)
        p[49] = C(84, 56, 71); p[50] = C(228, 253, 139); p[51] = C(156, 230, 89); p[52] = C(115, 191, 46);
        p[53] = C(85, 140, 34); p[54] = C(64, 110, 28);
        // BG1 ground (pal 4)
        p[65] = C(84, 56, 71); p[66] = C(156, 230, 89); p[67] = C(115, 191, 46); p[68] = C(85, 128, 34);
        p[69] = C(222, 216, 149); p[70] = C(206, 190, 120); p[71] = C(228, 253, 139);
        // sprite palettes 0-1 belong to the two player slots; the game uploads the chosen bird's colours
        for (int k = 0; k < 2; k++)
            for (int i = 0; i < SkinColors[0].Length; i++)
                p[128 + 16 * k + 1 + i] = C(SkinColors[0][i][0], SkinColors[0][i][1], SkinColors[0][i][2]);
        return Words(p);
    }

    // colours 1-12 of each bird: K outline, Y body, L belly, W wing/eye, O beak, R mouth, D wing shade, 8-12 accessories
    static readonly int[][][] SkinColors = {
        new[] { new[]{56,40,48}, new[]{248,196,40}, new[]{252,236,150}, new[]{255,255,255}, new[]{250,104,40}, new[]{214,56,36}, new[]{236,220,170}, new[]{0,0,0}, new[]{0,0,0} },          // classic
        new[] { new[]{40,40,60}, new[]{170,180,198}, new[]{228,234,244}, new[]{255,255,255}, new[]{196,200,214}, new[]{120,124,144}, new[]{206,212,226}, new[]{255,255,255}, new[]{0,0,0} },  // silver
        new[] { new[]{20,16,26}, new[]{44,38,54}, new[]{78,70,90}, new[]{255,255,255}, new[]{250,150,40}, new[]{200,80,30}, new[]{200,200,218}, new[]{255,214,60}, new[]{255,255,255} },     // sancto
        new[] { new[]{10,10,12}, new[]{62,62,72}, new[]{112,112,124}, new[]{214,214,224}, new[]{200,204,216}, new[]{140,140,156}, new[]{150,150,166}, new[]{34,26,40}, new[]{8,8,10} },       // metal
        new[] { new[]{48,0,8}, new[]{168,18,28}, new[]{220,70,70}, new[]{255,236,236}, new[]{236,214,196}, new[]{170,140,128}, new[]{232,176,176}, new[]{196,0,18}, new[]{255,40,40} },      // blood
        new[] { new[]{62,30,12}, new[]{196,116,52}, new[]{238,184,120}, new[]{250,236,214}, new[]{230,120,40}, new[]{150,40,24}, new[]{214,160,104}, new[]{246,176,84}, new[]{170,24,28}, new[]{120,62,24} },   // bronze: medal + plume
        new[] { new[]{96,62,0}, new[]{255,200,32}, new[]{255,240,150}, new[]{255,255,255}, new[]{255,134,0}, new[]{196,40,20}, new[]{232,176,40}, new[]{255,222,60}, new[]{224,0,48}, new[]{255,255,255}, new[]{60,140,255} }, // gold: crown + jewels
        new[] { new[]{60,8,0}, new[]{236,74,18}, new[]{255,176,56}, new[]{255,236,196}, new[]{255,220,0}, new[]{140,0,0}, new[]{232,124,44}, new[]{255,244,96}, new[]{255,146,0}, new[]{214,24,0} },          // fire: living flames
        new[] { new[]{20,44,96}, new[]{140,206,248}, new[]{226,248,255}, new[]{255,255,255}, new[]{84,146,222}, new[]{36,78,160}, new[]{184,222,250}, new[]{236,255,255}, new[]{255,255,255}, new[]{96,196,255} },  // ice: crystals + frost
        new[] { new[]{6,0,8}, new[]{46,14,56}, new[]{112,16,30}, new[]{84,66,100}, new[]{156,146,132}, new[]{255,96,0}, new[]{34,20,48}, new[]{236,226,196}, new[]{255,28,0}, new[]{255,214,40}, new[]{150,0,40} },  // OMEGA: horns, burning eye, embers
    };

    static byte[] SkinPal()
    {
        var p = new ushort[16 * SkinColors.Length];
        for (int k = 0; k < SkinColors.Length; k++)
            for (int i = 0; i < SkinColors[k].Length; i++)
                p[16 * k + 1 + i] = C(SkinColors[k][i][0], SkinColors[k][i][1], SkinColors[k][i][2]);
        return Words(p);
    }

    // ------------------------------------------------------------ BG1: pipes + ground
    static int PipeShade(double t)
    {
        if (t < 0.08) return 3;
        if (t < 0.22) return 2;
        if (t < 0.40) return 3;
        if (t < 0.66) return 4;
        if (t < 0.86) return 5;
        return 6;
    }

    static byte[] Bg1Tiles()
    {
        int[,] body = new int[8, 32];
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 32; x++)
            {
                int c;
                if (x < 2 || x > 29) c = 0;
                else if (x == 2 || x == 29) c = 1;
                else c = PipeShade((x - 3) / 26.0);
                body[y, x] = c;
            }
        int[,] cap = new int[16, 32];
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 32; x++)
            {
                int c;
                if (x == 0 || x == 31 || y == 0 || y == 15) c = 1;
                else c = PipeShade((x - 1) / 30.0);
                if (y == 14 && c != 1) c = 5;
                cap[y, x] = c;
            }
        int[,] ground = new int[32, 16];
        for (int y = 0; y < 32; y++)
            for (int x = 0; x < 16; x++)
            {
                int c;
                if (y == 0) c = 1;
                else if (y == 1) c = 7;
                else if (y < 10) c = (((x + y) & 15) < 8) ? 2 : 3;
                else if (y == 10) c = 4;
                else if (y == 11) c = 6;
                else c = 5;
                ground[y, x] = c;
            }
        var tiles = new List<byte[]>();
        tiles.Add(new byte[32]);
        for (int i = 0; i < 4; i++) tiles.Add(Tile4(body, i * 8, 0));
        for (int i = 0; i < 4; i++) tiles.Add(Tile4(cap, i * 8, 0));
        for (int i = 0; i < 4; i++) tiles.Add(Tile4(cap, i * 8, 8));
        for (int r = 0; r < 4; r++) for (int c = 0; c < 2; c++) tiles.Add(Tile4(ground, c * 8, r * 8));
        return Concat(tiles);
    }

    static byte[] Bg1Map()
    {
        var m = new ushort[2048];
        for (int col = 0; col < 64; col++)
            for (int row = 0; row < 32; row++)
            {
                ushort e = 0;
                if (row >= 24) { int r = Math.Min(row - 24, 3); e = (ushort)((13 + r * 2 + (col & 1)) | (4 << 10)); }
                m[(col >> 5) * 1024 + row * 32 + (col & 31)] = e;
            }
        return Words(m);
    }

    // ------------------------------------------------------------ BG2: clouds, city, bushes
    static void Disc(int[,] img, int cx, int cy, int r, int c)
    {
        for (int y = cy - r; y <= cy + r; y++)
        {
            if (y < 0 || y >= 192) continue;
            for (int x = cx - r; x <= cx + r; x++)
            {
                int dx = x - cx, dy = y - cy;
                if (dx * dx + dy * dy <= r * r + r) img[y, ((x % 256) + 256) % 256] = c;
            }
        }
    }

    static void Bg2(out byte[] tiles, out byte[] map)
    {
        int[,] img = new int[224, 256];
        var rnd = new Random(7);
        var cl = new List<int[]>();
        int nC = 13;
        for (int k = 0; k < nC; k++) cl.Add(new[] { k * 256 / nC + rnd.Next(-4, 5), 136 + rnd.Next(-6, 5), 13 + rnd.Next(0, 9) });
        foreach (var c in cl) Disc(img, c[0], c[1], c[2] + 1, 2);
        foreach (var c in cl) Disc(img, c[0], c[1], c[2], 1);
        for (int y = 138; y < 192; y++) for (int x = 0; x < 256; x++) img[y, x] = 1;

        int bx = 0;
        while (bx < 256)
        {
            int w = rnd.Next(14, 24);
            if (256 - (bx + w) < 14) w = 256 - bx;
            int top = rnd.Next(132, 162);
            for (int y = top; y < 192; y++)
                for (int x = bx; x < bx + w; x++)
                {
                    int c = 3;
                    if (x >= bx + w - 2 || y == top) c = 4;
                    else if (y > top + 2 && ((y - top - 3) % 5) < 2 && x > bx + 1 && x < bx + w - 3 && ((x - bx - 2) % 4) < 2) c = 5;
                    img[y, x] = c;
                }
            bx += w;
        }

        var bl = new List<int[]>();
        int nB = 13;
        for (int k = 0; k < nB; k++) bl.Add(new[] { k * 256 / nB + rnd.Next(-4, 5), 178 + rnd.Next(-4, 3), 10 + rnd.Next(0, 7) });
        foreach (var b in bl) Disc(img, b[0], b[1], b[2] + 1, 8);
        foreach (var b in bl) Disc(img, b[0], b[1], b[2], 7);
        foreach (var b in bl) Disc(img, b[0] - b[2] / 3, b[1] - b[2] / 3, b[2] / 2, 6);
        for (int y = 186; y < 192; y++) for (int x = 0; x < 256; x++) img[y, x] = 7;

        var list = new List<byte[]>();
        var dict = new Dictionary<string, int>();
        var m = new ushort[1024];
        byte[] blank = new byte[32];
        list.Add(blank); dict[Convert.ToBase64String(blank)] = 0;
        for (int ty = 0; ty < 28; ty++)
            for (int tx = 0; tx < 32; tx++)
            {
                byte[] t = Tile4(img, tx * 8, ty * 8);
                string key = Convert.ToBase64String(t);
                int idx;
                if (!dict.TryGetValue(key, out idx)) { idx = list.Count; list.Add(t); dict[key] = idx; }
                m[ty * 32 + tx] = (ushort)(idx | (2 << 10));
            }
        if (list.Count > 768) throw new Exception("BG2 has too many tiles: " + list.Count);
        Report += "BG2 unique tiles: " + list.Count + "\n";
        tiles = Concat(list);
        map = Words(m);
    }

    // ------------------------------------------------------------ BG3: fonts + panel
    static readonly Dictionary<char, string[]> Font = new Dictionary<char, string[]>
    {
        {' ', new[]{"     ","     ","     ","     ","     ","     ","     "}},
        {'0', new[]{" ### ","#   #","#  ##","# # #","##  #","#   #"," ### "}},
        {'1', new[]{"  #  "," ##  ","  #  ","  #  ","  #  ","  #  "," ### "}},
        {'2', new[]{" ### ","#   #","    #","   # ","  #  "," #   ","#####"}},
        {'3', new[]{"#####","   # ","  #  ","   # ","    #","#   #"," ### "}},
        {'4', new[]{"   # ","  ## "," # # ","#  # ","#####","   # ","   # "}},
        {'5', new[]{"#####","#    ","#### ","    #","    #","#   #"," ### "}},
        {'6', new[]{"  ## "," #   ","#    ","#### ","#   #","#   #"," ### "}},
        {'7', new[]{"#####","    #","   # ","  #  "," #   "," #   "," #   "}},
        {'8', new[]{" ### ","#   #","#   #"," ### ","#   #","#   #"," ### "}},
        {'9', new[]{" ### ","#   #","#   #"," ####","    #","   # "," ##  "}},
        {'A', new[]{" ### ","#   #","#   #","#####","#   #","#   #","#   #"}},
        {'B', new[]{"#### ","#   #","#   #","#### ","#   #","#   #","#### "}},
        {'C', new[]{" ### ","#   #","#    ","#    ","#    ","#   #"," ### "}},
        {'D', new[]{"#### ","#   #","#   #","#   #","#   #","#   #","#### "}},
        {'E', new[]{"#####","#    ","#    ","#### ","#    ","#    ","#####"}},
        {'F', new[]{"#####","#    ","#    ","#### ","#    ","#    ","#    "}},
        {'G', new[]{" ### ","#   #","#    ","# ###","#   #","#   #"," ####"}},
        {'H', new[]{"#   #","#   #","#   #","#####","#   #","#   #","#   #"}},
        {'I', new[]{" ### ","  #  ","  #  ","  #  ","  #  ","  #  "," ### "}},
        {'J', new[]{"  ###","   # ","   # ","   # ","   # ","#  # "," ##  "}},
        {'K', new[]{"#   #","#  # ","# #  ","##   ","# #  ","#  # ","#   #"}},
        {'L', new[]{"#    ","#    ","#    ","#    ","#    ","#    ","#####"}},
        {'M', new[]{"#   #","## ##","# # #","# # #","#   #","#   #","#   #"}},
        {'N', new[]{"#   #","#   #","##  #","# # #","#  ##","#   #","#   #"}},
        {'O', new[]{" ### ","#   #","#   #","#   #","#   #","#   #"," ### "}},
        {'P', new[]{"#### ","#   #","#   #","#### ","#    ","#    ","#    "}},
        {'Q', new[]{" ### ","#   #","#   #","#   #","# # #","#  # "," ## #"}},
        {'R', new[]{"#### ","#   #","#   #","#### ","# #  ","#  # ","#   #"}},
        {'S', new[]{" ####","#    ","#    "," ### ","    #","    #","#### "}},
        {'T', new[]{"#####","  #  ","  #  ","  #  ","  #  ","  #  ","  #  "}},
        {'U', new[]{"#   #","#   #","#   #","#   #","#   #","#   #"," ### "}},
        {'V', new[]{"#   #","#   #","#   #","#   #","#   #"," # # ","  #  "}},
        {'W', new[]{"#   #","#   #","#   #","# # #","# # #","# # #"," # # "}},
        {'X', new[]{"#   #","#   #"," # # ","  #  "," # # ","#   #","#   #"}},
        {'Y', new[]{"#   #","#   #"," # # ","  #  ","  #  ","  #  ","  #  "}},
        {'Z', new[]{"#####","    #","   # ","  #  "," #   ","#    ","#####"}},
        {'!', new[]{"  #  ","  #  ","  #  ","  #  ","  #  ","     ","  #  "}},
        {'-', new[]{"     ","     ","     ","#####","     ","     ","     "}},
        {'.', new[]{"     ","     ","     ","     ","     "," ##  "," ##  "}},
        {'@', new[]{" ### ","#   #","# ###","# # #","# ###","#    "," ####"}},
        {'<', new[]{"   # ","  #  "," #   ","#    "," #   ","  #  ","   # "}},
        {'>', new[]{" #   ","  #  ","   # ","    #","   # ","  #  "," #   "}},
        {'[', new[]{" ### "," #   "," #   "," #   "," #   "," #   "," ### "}},
        {']', new[]{" ### ","   # ","   # ","   # ","   # ","   # "," ### "}},
    };

    // BG3 tile bases (must match BaseTab / panel tiles in game.asm)
    public const int SmallBase = 0, BigBase = 64, PanelSmallBase = 244, PanelBigBase = 292, BorderBase = 472;

    static bool On(char ch, int gx, int gy)
    {
        string[] g = Font[ch];
        if (g[gy].Length != 5) throw new Exception("font row width " + ch);
        return g[gy][gx] == '#';
    }

    static int[,] Shadow(int[,] img, int size, Func<int, bool> src, int from, int to)
    {
        var copy = (int[,])img.Clone();
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                if (src(img[y, x]) && x + 1 < size && y + 1 < size && img[y + 1, x + 1] == from) copy[y + 1, x + 1] = to;
        return copy;
    }

    static int[,] GlyphSmall(char ch, bool panel)
    {
        int[,] img = new int[8, 8];
        if (panel) for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) img[y, x] = 1;
        int fill = panel ? 3 : 1;
        for (int gy = 0; gy < 7; gy++) for (int gx = 0; gx < 5; gx++) if (On(ch, gx, gy)) img[gy, gx + 1] = fill;
        if (panel) return Shadow(img, 8, v => v == 3, 1, 2);
        return Shadow(img, 8, v => v == 1, 0, 3);
    }

    static int[,] GlyphBig(char ch, bool panel)
    {
        int[,] img = new int[16, 16];
        if (panel) for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++) img[y, x] = 1;
        int fill = panel ? 3 : 1;
        for (int gy = 0; gy < 7; gy++)
            for (int gx = 0; gx < 5; gx++)
                if (On(ch, gx, gy))
                    for (int dy = 0; dy < 2; dy++) for (int dx = 0; dx < 2; dx++) img[1 + 2 * gy + dy, 2 + 2 * gx + dx] = fill;
        if (panel) return Shadow(img, 16, v => v == 3, 1, 2);
        // outline (8-neighbourhood) then drop shadow
        var o = (int[,])img.Clone();
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                if (img[y, x] != 0) continue;
                bool near = false;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int yy = y + dy, xx = x + dx;
                        if (yy >= 0 && yy < 16 && xx >= 0 && xx < 16 && img[yy, xx] == 1) near = true;
                    }
                if (near) o[y, x] = 2;
            }
        return Shadow(o, 16, v => v == 1 || v == 2, 0, 3);
    }

    static byte[] Bg3Tiles()
    {
        var t = new List<byte[]>();
        string gl = Assembler.Glyphs;
        foreach (char ch in gl) t.Add(Tile2(GlyphSmall(ch, false), 0, 0));
        Pad(t, BigBase);
        foreach (char ch in gl) { var b = GlyphBig(ch, false); t.Add(Tile2(b, 0, 0)); t.Add(Tile2(b, 8, 0)); t.Add(Tile2(b, 0, 8)); t.Add(Tile2(b, 8, 8)); }
        Pad(t, PanelSmallBase);
        foreach (char ch in gl) t.Add(Tile2(GlyphSmall(ch, true), 0, 0));
        Pad(t, PanelBigBase);
        foreach (char ch in gl) { var b = GlyphBig(ch, true); t.Add(Tile2(b, 0, 0)); t.Add(Tile2(b, 8, 0)); t.Add(Tile2(b, 0, 8)); t.Add(Tile2(b, 8, 8)); }
        Pad(t, BorderBase);
        int[,] p = new int[24, 24];
        for (int y = 0; y < 24; y++)
            for (int x = 0; x < 24; x++)
            {
                int c = 1;
                if (x == 0 || y == 0 || x == 23 || y == 23) c = 3;
                else if (x == 1 || y == 1 || x == 22 || y == 22) c = 2;
                p[y, x] = c;
            }
        p[0, 0] = p[0, 23] = p[23, 0] = p[23, 23] = 0;
        p[1, 1] = p[1, 22] = p[22, 1] = p[22, 22] = 3;
        for (int ty = 0; ty < 3; ty++) for (int tx = 0; tx < 3; tx++) t.Add(Tile2(p, tx * 8, ty * 8));
        if (t.Count > 512) throw new Exception("too many BG3 tiles");
        Report += "BG3 tiles: " + t.Count + "\n";
        return Concat(t);
    }

    static void Pad(List<byte[]> t, int n)
    {
        if (t.Count > n) throw new Exception("BG3 tile section overflows into " + n);
        while (t.Count < n) t.Add(new byte[16]);
    }

    // ------------------------------------------------------------ sprites: bird
    static readonly string[] BirdBody = {
        "......KKKKKK....",
        "....KKYYYKWWK...",
        "...KYYYYKWWWWK..",
        "..KYYYYYKWWWKWK.",
        ".KYYYYYYKWWWKWK.",
        ".KYYYYYYYKWWWWK.",
        ".KYYYYYYYYKKKKKK",
        ".KYYYYYYYKOOOOOK",
        "..KYYYLLKOKKKKK.",
        "..KLLLLLLKRRRRK.",
        "...KKLLLLLKKKKK.",
        ".....KKKKK......",
    };
    static readonly string[][] Wings = {
        new[]{ "..KKK..", ".KWWWK.", "KWWWWWK", "KWWWWDK", ".KKKKK." },
        new[]{ ".KKKK..", "KWWWWK.", "KWWWWWK", "KDWWWDK", ".KDDDK." },
        new[]{ ".KKKKK.", "KDWWWWK", "KWWWWWK", ".KWWWK.", "..KKK.." },
    };
    static readonly int[] WingRow = { 2, 4, 6 };

    static int Px(char c)
    {
        switch (c)
        {
            case 'K': return 1; case 'Y': return 2; case 'L': return 3; case 'W': return 4;
            case 'O': return 5; case 'R': return 6; case 'D': return 7; case '8': return 8; case '9': return 9;
            case 'a': return 10; case 'b': return 11; case 'c': return 12;
            default: return 0;
        }
    }

    // accessories drawn over the base bird (16x16, '.' = keep), before rotation
    static readonly string[][] SkinOverlay = {
        new string[0],
        new[] {   // silver: sparkle
            "................", "................", "................", "................",
            "....8...........", "...888..........", "....8..........." },
        new[] {   // sancto: halo + white collar
            "......88888.....", ".....8.....8....", "................", "................",
            "................", "................", "................", "................",
            "................", ".......99.......", ".......99......." },
        new[] {   // metal: spiky hair + sunglasses
            ".....8..8..8....", "....88888888....", "...888888888....", "..88.....9999...",
            "..8.....999999..", "..8.....99W999.." },
        new[] {   // blood: red pupil, splatter, drips
            "................", "................", "................", "................",
            "................", "............9...", "............9...", "................",
            ".....8..........", "....88..........", "................", "................",
            "................", "................", ".....8...8......", ".....8.........." },
        new[] {   // bronze: warrior plume and a medal on a ribbon
            "......999.......", ".....99999......", "................", "................",
            "................", "................", "................", "................",
            "................", "......9.9.......", ".......9........", "......888.......",
            "......8a8.......", ".......8........" },
        new[] {   // gold: crown with jewels, shiny body
            "......8.8.8.....", "......88888.....", "......8b898.....", "................",
            "...a............", "..aaa...........", "...a............" },
        new[] {   // fire: base of the flame crest (the tips flicker, see SkinAnim)
            "................", "................", "......aaa.......", ".......9........" },
        new[] {   // ice: crystal crest and icicles
            ".....8....8.....", ".....88.a88.....", "................", "................",
            "................", "................", "................", "................",
            "................", "................", "................", "................",
            "................", "................", "......a.a.a.....", ".......a........" },
        new[] {   // OMEGA: horns, burning eye, spiked back, blood-red markings
            "...8.......8....", "...88.....88....", "....88....88....", "..........99....",
            ".........9999...", ".........99a9...", "8........99a9...", "..........9999..",
            "8...............", "................", "...b..b.........", "................",
            "8..............." },
    };

    // per-wing-frame accessories, so these birds animate while flapping
    static readonly Dictionary<int, string[][]> SkinAnim = new Dictionary<int, string[][]> {
        { 7, new[] {    // fire: the crest and tail burn
            new[] { "......8..9......", ".....989.98.....", "", "", "", "", "", "", "a...............", "9a..............", "8..............." },
            new[] { ".......9..8.....", "......898.9.....", "", "", "", "", "", "", "................", "a9..............", "98..............", "a..............." },
            new[] { ".....9...8......", "......99889.....", "", "", "", "", "", "", "9...............", "8a..............", "a..............." },
        } },
        { 8, new[] {    // ice: frost sparkles drift around the body
            new[] { "", "", "", "..9.............", "", "", "", "", "", "", "", "...........9...." },
            new[] { "", "", "", "", "", "...9............", "", "", "", "", "", "", "", "..............9." },
            new[] { "", "", "9...............", "", "", "", "", "", "", "", "", "", ".........9......" },
        } },
        { 9, new[] {    // OMEGA: embers rise from the wings and tail
            new[] { "..a.............", "", "", "", "", "", "", "", "", "", "", "", "", "..a.......9.....", "", "...9............" },
            new[] { "..........a.....", "", "", "", "", "", "", "", "", "", "", "", "", "....9...........", "..a.........a...", "" },
            new[] { "a...............", "", "", "", "", "", "", "", "", "", "", "", "", "", "....a.....9.....", ".9.............." },
        } },
    };

    static int[,] SkinFrame(int skin, int wing)
    {
        int[,] f = BirdFrame(wing);
        Overlay(f, SkinOverlay[skin]);
        string[][] anim;
        if (SkinAnim.TryGetValue(skin, out anim)) Overlay(f, anim[wing]);
        if (skin == 9)      // OMEGA: dark wings with a red edge
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 8; x++)
                    if (f[y, x] == 7) f[y, x] = 11;
        return f;
    }

    static void Overlay(int[,] f, string[] o)
    {
        for (int y = 0; y < o.Length; y++)
        {
            if (o[y].Length == 0) continue;
            if (o[y].Length != 16) throw new Exception("overlay row width");
            for (int x = 0; x < 16; x++) if (o[y][x] != '.') f[y, x] = Px(o[y][x]);
        }
    }

    static int[,] BirdFrame(int wing)
    {
        int[,] f = new int[16, 16];
        for (int y = 0; y < 12; y++)
        {
            if (BirdBody[y].Length != 16) throw new Exception("bird row width");
            for (int x = 0; x < 16; x++) f[y + 2, x] = Px(BirdBody[y][x]);
        }
        string[] w = Wings[wing];
        for (int y = 0; y < w.Length; y++)
            for (int x = 0; x < w[y].Length; x++)
                if (w[y][x] != '.') f[WingRow[wing] + y + 2, x] = Px(w[y][x]);
        return f;
    }

    static int[,] Rotate(int[,] src, double deg)
    {
        double th = deg * Math.PI / 180, c = Math.Cos(th), s = Math.Sin(th);
        int[,] d = new int[16, 16];
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                double dx = x + 0.5 - 8, dy = y + 0.5 - 8;
                double sx = c * dx + s * dy + 8, sy = -s * dx + c * dy + 8;
                int ix = (int)Math.Floor(sx), iy = (int)Math.Floor(sy);
                if (ix >= 0 && ix < 16 && iy >= 0 && iy < 16) d[y, x] = src[iy, ix];
            }
        return d;
    }

    // one 64-tile (2 KB) sheet per bird; the game copies the chosen one into a sprite slot
    static byte[] SprTiles()
    {
        var t = new List<byte[]>();
        double[] angles = { -25, 0, 30, 60, 90 };
        for (int skin = 0; skin < SkinOverlay.Length; skin++)
        {
            int[,] sheet = new int[32, 128];
            for (int a = 0; a < 5; a++)
                for (int w = 0; w < 3; w++)
                {
                    int k = a * 3 + w;
                    int[,] f = Rotate(SkinFrame(skin, w), angles[a]);
                    int ox = (k % 8) * 16, oy = (k / 8) * 16;
                    for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++) sheet[oy + y, ox + x] = f[y, x];
                }
            for (int ty = 0; ty < 4; ty++) for (int tx = 0; tx < 16; tx++) t.Add(Tile4(sheet, tx * 8, ty * 8));
        }
        return Concat(t);
    }
}
