using System;
using System.Drawing;
using System.IO;
using Chibi;

// Build tool: slices the bundled sheets into one small PNG per frame. Usage: Pack <assets> <cache>
static class Pack
{
    static int Main(string[] args)
    {
        if (args.Length != 2) { Console.Error.WriteLine("Usage: Pack <assets> <cache>"); return 2; }
        try
        {
            string assets = args[0], cache = args[1];
            int frames = 0;
            foreach (string pack in Directory.GetDirectories(assets))
            {
                if (File.Exists(Path.Combine(pack, "portrait.png"))) continue;
                string target = Path.Combine(cache, Path.GetFileName(pack));
                frames += Sheet(pack, "hero", target, 0);
                frames += Sheet(pack, "action", target, 16);
            }
            frames += Sheet(assets, "guests", cache, 32);
            frames += Sheet(assets, "duel", cache, 48);
            frames += Sheet(assets, "spells", cache, 64);
            for(int i=0;i<Art.Guests.Length;i++)
                frames += Sheet(assets, Art.Guests[i], cache, (int)Cel.Drake+8*i);
            Console.WriteLine("Packed {0} frames", frames);
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }

    static int Sheet(string source, string name, string target, int offset)
    {
        string path = Path.Combine(source, name + ".png");
        if (!File.Exists(path)) return 0;
        int count = 0;
        foreach (Size size in Art.Pack(path, Path.Combine(target, name), offset)) if (!size.IsEmpty) count++;
        return count;
    }
}
