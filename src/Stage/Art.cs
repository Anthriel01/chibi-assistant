﻿using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace Chibi
{
    // Numbering matches the row-major order of each sheet.
    internal enum Cel
    {
        Stand, Blink, Wave, Laugh, Crouch, Jump, Startle, Blush,
        Sit, Think, Sleep, Yawn, Run, Stride, Walk, Pant,
        Cheer, Sulk, Cry, Kiss, Guard, Strike, Block, Win,
        Turn, Magic, Wizard, Prince, Glitch, Red, Pixel, Kick,
        Dragon, Sniff, Fly, Gallop, Cat, Stalk, Leap, Ball,
        Courier, Flower, Fencer, Lunge, Shut, Open, Mirror, Ghost,
        Rival, Wind=64, Fire, Shield, Trap, Halo, Candy, Toast, Bunny,
        Drake=80, Hare=88, Kit=96, Raven=104, Pizza=112, Fox=120, FencerHD=128, Witcher=136,
        Nel=144, LittleNel=152, Mango=160
    }

    // Frames live as small PNGs (packed by scripts/pack.ps1, or sliced here for custom folders) and are
    // decoded on demand. A returned bitmap stays valid until Capacity-1 other frames have been requested;
    // callers draw it right away and may keep the reference only for identity checks.
    internal sealed class Art : IDisposable
    {
        internal const int FrameSize = 192;
        internal static readonly string[] Guests={"dragon","rabbit","cat","raven","pizza","fox","dante","geralt","nel","little-nel","mango"};
        static readonly int Count = (int)Cel.Drake+Guests.Length*8;
        const int Capacity = 16;
        static readonly Cel[] GuestDefaults={Cel.Dragon,Cel.Bunny,Cel.Cat,Cel.Ghost,Cel.Rival,Cel.Courier,Cel.Rival,Cel.Bunny,
            Cel.Courier,Cel.Bunny,Cel.Bunny};
        const int Opaque = 64;
        const int MaxTracedPixels = 2560 * 2560;
        const string PackVersion = "chibi-pack-1";
        static readonly int[] Substitute = { 2,9,7,2, 4,5,6,2, 1,5,2,7, 6,6,0,5 };

        // A source is a packed file path, an encoded byte[] or null when the cel is absent.
        readonly object[] sources = new object[Count];
        readonly Bitmap[] cache = new Bitmap[Count];
        readonly long[] used = new long[Count];
        long clock;
        int cached;
        bool disposed;

        public static string Root { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets"); } }
        static string CacheRoot { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cache"); } }
        public bool HasRival { get { return sources[(int)Cel.Rival] != null; } }
        public bool HasActions { get { return sources[(int)Cel.Cheer] != null; } }
        public bool PixelArt { get; private set; }
        static bool IsPixelPack(string folder)
        {
            return String.Equals(new DirectoryInfo(folder).Name,"Kivilcim",StringComparison.OrdinalIgnoreCase);
        }
        public Bitmap this[Cel cel]
        {
            get
            {
                if (disposed) throw new ObjectDisposedException("Art");
                int i = (int)cel;
                Bitmap frame = Frame(i);
                if (frame == null && i >= (int)Cel.Drake) frame = Frame((int)GuestDefaults[(i-(int)Cel.Drake)/8]);
                if (frame == null && i >= (int)Cel.Drake) frame = Frame((int)Cel.Bunny);
                if (frame == null && i >= 16 && i < 32) frame = Frame(Substitute[i - 16]);
                return frame ?? Frame(0);
            }
        }

        // Frames are trimmed, so a cel's visible bounds are always (0,0) to this size.
        internal Size Measure(Cel cel)
        {
            Bitmap frame = this[cel];
            return frame == null ? Size.Empty : frame.Size;
        }

        public Art(string folder)
        {
            PixelArt=IsPixelPack(folder);
            try
            {
                string single = Path.Combine(folder, "portrait.png");
                if (File.Exists(single))
                {
                    using (Bitmap b = Open(single)) Store(0, Fit(b, FrameSize));
                }
                else
                {
                    Load(folder, "hero.png", 0, true);
                    Load(folder, "action.png", 16, false);
                }
                Load(Root, "guests.png", 32, true);
                Load(Root, "duel.png", 48, false);
                Load(Root, "spells.png", 64, true);
                for(int i=0;i<Guests.Length;i++)
                    Load(Root,Guests[i]+".png",(int)Cel.Drake+i*8,false);
            }
            catch { Dispose(); throw; }
        }

        Bitmap Frame(int i)
        {
            Bitmap frame = cache[i];
            if (frame == null)
            {
                if (sources[i] == null) return null;
                try { frame = Decode(i); }
                catch (Exception e) { Trace.WriteLine("Frame " + (Cel)i + " unavailable: " + e.Message); }
                if (frame == null) { sources[i] = null; return null; }
                if (cached == Capacity) Evict();
                cache[i] = frame;
                cached++;
            }
            used[i] = ++clock;
            return frame;
        }

        // Stand is the last-resort fallback, so it is never evicted.
        void Evict()
        {
            int oldest = -1;
            for (int i=1; i<Count; i++)
                if (cache[i] != null && (oldest < 0 || used[i] < used[oldest])) oldest = i;
            cache[oldest].Dispose();
            cache[oldest] = null;
            cached--;
        }

        Bitmap Decode(int i)
        {
            var path = sources[i] as string;
            using (Stream stream = path != null
                ? (Stream)new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)
                : new MemoryStream((byte[])sources[i], false))
            using (var img = Image.FromStream(stream, false, true))
            {
                var output = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppPArgb);
                try
                {
                    using (var g = Graphics.FromImage(output))
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(img, new Rectangle(Point.Empty, output.Size), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel);
                    }
                    return output;
                }
                catch { output.Dispose(); throw; }
            }
        }

        void Store(int i, Bitmap frame)
        {
            if (frame == null) return;
            using (frame)
            using (var stream = new MemoryStream())
            {
                frame.Save(stream, ImageFormat.Png);
                sources[i] = stream.ToArray();
            }
        }

        static Bitmap Open(string path)
        {
            using (var f = File.OpenRead(path))
            {
                var h = new byte[24];
                if (f.Length > 16777216 || f.Read(h,0,h.Length) != h.Length ||
                    BitConverter.ToUInt32(h,0) != 0x474e5089 || BitConverter.ToUInt32(h,4) != 0x0a1a0a0d)
                    throw new InvalidDataException("Geçerli bir PNG seçin (en fazla 16 MB).");
                for (int i=16; i<=20; i+=4)
                {
                    int dim = System.Net.IPAddress.NetworkToHostOrder(BitConverter.ToInt32(h,i));
                    if (dim < 4 || dim > 4096) throw new InvalidDataException("PNG boyutu 4–4096 piksel olmalı.");
                }
                f.Position = 0;
                using (var img = Image.FromStream(f, false, true)) return new Bitmap(img);
            }
        }

        void Load(string folder, string name, int offset, bool required)
        {
            string path = Path.Combine(folder,name);
            if (Attach(path, offset)) return;
            if (!required && !File.Exists(path)) return;
            using (Bitmap sheet = Open(path))
                Slice(sheet, offset, PixelArt && offset<32, delegate(int i, Bitmap frame) { Store(offset+i, frame); });
            // The sheet-sized scratch buffers would otherwise linger on the large object heap.
            GC.Collect();
        }

        // Uses the packed frames of a bundled sheet, unless the sheet was edited after packing.
        bool Attach(string sheet, int offset)
        {
            string root = Path.GetFullPath(Root) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(sheet);
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return false;
            string folder = Path.Combine(CacheRoot, Path.ChangeExtension(full.Substring(root.Length), null));
            string stampFile = Path.Combine(folder, "stamp.txt");
            if (!File.Exists(stampFile)) return false;
            string[] stamp = File.ReadAllLines(stampFile);
            int mask;
            if (stamp.Length != 2 || !int.TryParse(stamp[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out mask)) return false;
            if (!stamp[0].StartsWith(PackVersion + " ", StringComparison.Ordinal)) return false;
            if (File.Exists(full) && stamp[0] != Stamp(full)) return false;
            var files = new string[offset>=64 ? 8 : 16];
            for (int i=0; i<files.Length; i++)
            {
                if ((mask & 1<<i) == 0) continue;
                files[i] = FramePath(folder, i);
                if (!File.Exists(files[i])) return false;
            }
            for (int i=0; i<files.Length; i++) if (files[i] != null) sources[offset+i] = files[i];
            return true;
        }

        static string FramePath(string folder, int i)
        {
            return Path.Combine(folder, i.ToString("00", CultureInfo.InvariantCulture) + ".png");
        }

        // Length plus the PNG tail, which holds the checksum of the image data. Survives copying and zipping.
        static string Stamp(string path)
        {
            using (var f = File.OpenRead(path))
            {
                var tail = new byte[(int)Math.Min(24, f.Length)];
                f.Position = f.Length - tail.Length;
                int read = f.Read(tail, 0, tail.Length);
                return PackVersion + " " + f.Length.ToString(CultureInfo.InvariantCulture) + " " + BitConverter.ToString(tail, 0, read);
            }
        }

        // Build-time half of Attach: writes one sheet's frames and its stamp. Returns the frame sizes.
        internal static Size[] Pack(string sheetPath, string folder, int offset)
        {
            var sizes = new Size[16];
            int mask = 0;
            Directory.CreateDirectory(folder);
            using (Bitmap sheet = Open(sheetPath))
                Slice(sheet, offset, offset<32 && IsPixelPack(Path.GetDirectoryName(sheetPath)), delegate(int i, Bitmap frame) {
                    if (frame == null) return;
                    sizes[i] = frame.Size;
                    using (frame) frame.Save(FramePath(folder, i), ImageFormat.Png);
                    mask |= 1<<i;
                });
            File.WriteAllLines(Path.Combine(folder, "stamp.txt"),
                new[] { Stamp(sheetPath), mask.ToString("X", CultureInfo.InvariantCulture) });
            return sizes;
        }

        static Rectangle[] Cells(int width, int height, int offset)
        {
            // Art-directed gutters for the included sheets. Custom packs use equal cells.
            int[] x = null, y = null;
            if (width == 1254 && height == 1254)
            {
                if (offset == 32) { x = new[] {0,302,593,925,1254}; y = new[] {0,301,598,927,1254}; }
                if (offset == 16) y = new[] {0,312,614,925,1254};
                if (offset == 0) y = new[] {0,314,625,931,1254};
            }
            if (offset == 48 && width == 1261) { x = new[] {0,300,579,984,1261}; y = new[] {0,330,617,941,height}; }
            if (offset == 64 && width == 1774) x = new[] {0,435,893,1323,1774};
            int rows = offset >= 64 ? 2 : 4;
            var cells = new Rectangle[rows*4];
            for (int i=0; i<cells.Length; i++)
            {
                int col=i%4, row=i/4;
                if (offset == 48 && x != null) x[2] = new[] {580,574,557,545}[row];
                cells[i] = Rectangle.FromLTRB(x==null ? col*width/4 : x[col],
                    y==null ? row*height/rows : y[row],
                    x==null ? (col+1)*width/4 : x[col+1],
                    y==null ? (row+1)*height/rows : y[row+1]);
            }
            return cells;
        }

        // Emits every cell's trimmed frame (null when empty). Straight gutters cut limbs and blades that reach
        // over them, so each connected shape goes as a whole to the cell holding most of it.
        static void Slice(Bitmap sheet, int offset, bool pixelArt, Action<int,Bitmap> emit)
        {
            int w = sheet.Width, h = sheet.Height;
            Rectangle[] cells = Cells(w, h, offset);
            if ((long)w*h > MaxTracedPixels)
            {
                for (int c=0; c<cells.Length; c++)
                    using (Bitmap cell = sheet.Clone(cells[c], PixelFormat.Format32bppArgb)) emit(c, Fit(cell, FrameSize,pixelArt));
                return;
            }
            var pixels = new int[w*h];
            var data = sheet.LockBits(new Rectangle(0,0,w,h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try { for (int y=0; y<h; y++) Marshal.Copy(IntPtr.Add(data.Scan0, y*data.Stride), pixels, y*w, w); }
            finally { sheet.UnlockBits(data); }

            byte[] owner = Claim(pixels, w, h, cells);
            for (int c=0; c<cells.Length; c++)
            {
                int l=w, r=-1, t=h, b=-1;
                for (int p=0; p<owner.Length; p++)
                {
                    if (owner[p] != c+1) continue;
                    int px=p%w, py=p/w;
                    if (px<l) l=px;
                    if (px>r) r=px;
                    if (py<t) t=py;
                    b=py;
                }
                if (r<l) { emit(c, null); continue; }
                using (var shape = new Bitmap(r-l+1, b-t+1, PixelFormat.Format32bppArgb))
                {
                    var line = new int[shape.Width];
                    var bits = shape.LockBits(new Rectangle(Point.Empty, shape.Size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                    try
                    {
                        for (int y=t; y<=b; y++)
                        {
                            for (int x=l; x<=r; x++) line[x-l] = owner[y*w+x] == c+1 ? pixels[y*w+x] : 0;
                            Marshal.Copy(line, 0, IntPtr.Add(bits.Scan0, (y-t)*bits.Stride), line.Length);
                        }
                    }
                    finally { shape.UnlockBits(bits); }
                    emit(c, Fit(shape, FrameSize,pixelArt));
                }
            }
        }

        // Maps each visible pixel to its cell number + 1.
        static byte[] Claim(int[] pixels, int w, int h, Rectangle[] cells)
        {
            const byte Pending = 255;
            var home = new byte[pixels.Length];
            for (int c=0; c<cells.Length; c++)
                for (int y=cells[c].Top; y<cells[c].Bottom; y++)
                    for (int x=cells[c].Left; x<cells[c].Right; x++) home[y*w+x] = (byte)(c+1);

            var owner = new byte[pixels.Length];
            var queue = new int[pixels.Length];
            int tail = 0;
            for (int seed=0; seed<pixels.Length; seed++)
            {
                if (owner[seed] != 0 || (uint)pixels[seed]>>24 < Opaque) continue;
                int first = tail;
                owner[seed] = Pending;
                queue[tail++] = seed;
                var share = new int[cells.Length+1];
                for (int head=first; head<tail; head++)
                {
                    share[home[queue[head]]]++;
                    tail = Spread(queue, head, tail, pixels, owner, w, h, Opaque, Pending);
                }
                int best = 0;
                for (int c=1; c<share.Length; c++) if (share[c] > share[best]) best = c;
                // Shapes without a clear home (touching sprites, opaque sheets) are split at the gutter.
                bool whole = share[best]*5L >= (tail-first)*4L;
                for (int q=first; q<tail; q++) owner[queue[q]] = whole ? (byte)best : home[queue[q]];
            }
            // Soft edges follow the nearest solid shape; detached haze stays in its own cell.
            for (int head=0; head<tail; head++)
                tail = Spread(queue, head, tail, pixels, owner, w, h, 1, owner[queue[head]]);
            for (int p=0; p<owner.Length; p++)
                if (owner[p] == 0 && (uint)pixels[p]>>24 != 0) owner[p] = home[p];
            return owner;
        }

        static int Spread(int[] queue, int head, int tail, int[] pixels, byte[] owner, int w, int h, int alpha, byte mark)
        {
            int x = queue[head]%w, y = queue[head]/w;
            for (int ny=Math.Max(0,y-1); ny<=Math.Min(h-1,y+1); ny++)
                for (int nx=Math.Max(0,x-1); nx<=Math.Min(w-1,x+1); nx++)
                {
                    int n = ny*w+nx;
                    if (owner[n] != 0 || (uint)pixels[n]>>24 < alpha) continue;
                    owner[n] = mark;
                    queue[tail++] = n;
                }
            return tail;
        }
        static Bitmap Fit(Bitmap src, int size,bool pixelArt=false)
        {
            int w=src.Width, h=src.Height, l=w, r=-1, t=h, b=-1;
            var data=src.LockBits(new Rectangle(0,0,w,h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] line = new byte[w*4];
                for (int y=0; y<h; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),line,0,line.Length);
                    for (int x=0; x<w; x++)
                    {
                        if (line[4*x+3] < Opaque) continue;
                        l=Math.Min(l,x); r=Math.Max(r,x); t=Math.Min(t,y); b=y;
                    }
                }
            }
            finally { src.UnlockBits(data); }
            if (r<l) return null;
            int width=r-l+1, height=b-t+1;
            double scale=(double)size/Math.Max(width,height);
            Bitmap output=new Bitmap(Math.Max(1,(int)Math.Round(width*scale)),Math.Max(1,(int)Math.Round(height*scale)),PixelFormat.Format32bppPArgb);
            using (var g=Graphics.FromImage(output))
            {
                g.InterpolationMode=pixelArt ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
                if(pixelArt) g.PixelOffsetMode=PixelOffsetMode.Half;
                g.DrawImage(src,new Rectangle(Point.Empty,output.Size),l,t,width,height,GraphicsUnit.Pixel);
            }
            return output;
        }
        public void Trim(Cel rest)
        {
            for(int i=2;i<Count;i++)
            {
                if(i==(int)rest || cache[i]==null) continue;
                cache[i].Dispose();cache[i]=null;cached--;
            }
        }

        public void Validate()
        {
            if(Frame(0)==null) throw new InvalidDataException("İlk kare boş.");
        }
        public void Dispose()
        {
            disposed=true;
            for (int i=0; i<Count; i++) { if (cache[i]!=null) cache[i].Dispose(); cache[i]=null; }
            cached=0;
        }
    }
}
