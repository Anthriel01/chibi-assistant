[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][ValidateSet('dragon','rabbit','cat','raven','fox','pizza','dante','geralt','nel','little-nel','mango','Kivilcim')][string]$Name,
    [switch]$GreenScreen,
    [switch]$MagentaScreen,
    [switch]$Action,
    [switch]$Replace
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$target=Join-Path (Split-Path -Parent $PSScriptRoot) "assets\$Name.png"
if($GreenScreen -and $MagentaScreen){throw "Select only one chroma key."}
$hero=$Name -eq 'Kivilcim'
if($Action -and !$hero){throw "Only hero packs have an action sheet."}
if($hero){
    $sheet=if($Action){'action'}else{'hero'}
    $target=Join-Path (Split-Path -Parent $PSScriptRoot) "assets\Kivilcim\$sheet.png"
    New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
}
if((Test-Path -LiteralPath $target) -and !$Replace){ throw "Use -Replace to update $Name.png" }
if(!(('GuestAtlas' -as [type]))){
    Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class GuestAtlas
{
    public static void Import(string source,string destination,bool key,bool magenta,bool hero)
    {
        using(var file=Image.FromFile(source))
        {
            if(file.Width<512 || file.Width>4096 || file.Height<256 || file.Height>2304 ||
               (hero ? Math.Abs(file.Width-file.Height)>file.Width/10 :
                file.Width < 1.68*file.Height || file.Width > 2.1*file.Height))
                throw new InvalidDataException("Unexpected sprite sheet aspect ratio.");
            int w=Math.Min(1024,file.Width),h=(int)Math.Round((double)w*file.Height/file.Width);
            using(var sheet=new Bitmap(w,h,PixelFormat.Format32bppArgb))
            {
                using(var g=Graphics.FromImage(sheet))
                {
                    g.InterpolationMode=hero ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    g.DrawImage(file,new Rectangle(0,0,w,h));
                }
                var data=sheet.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
                int rows=hero ? 4 : 2;
                int[] row=new int[w],area=new int[4*rows];
                try {
                    for(int y=0;y<h;y++)
                    {
                        var p=IntPtr.Add(data.Scan0,y*data.Stride);
                        Marshal.Copy(p,row,0,w);
                        for(int x=0;x<w;x++)
                        {
                            int c=row[x],alpha=(int)((uint)c>>24),r=c>>16&255,g=c>>8&255,b=c&255;
                            if(magenta)
                            {
                                int spill=Math.Min(r,b)-g;
                                if(spill>18) {
                                    alpha=Math.Max(0,255-(spill-18)*2);
                                    r=Math.Max(0,r-spill+12);
                                    b=Math.Max(0,b-spill+12);
                                }
                            }
                            else if(key)
                            {
                                int spill=g-Math.Max(r,b);
                                if(spill>10) {
                                    alpha=Math.Max(0,255-(spill-10)*2);
                                    g=Math.Min(g,Math.Max(r,b)+6);
                                }
                            }
                            row[x]=alpha<12 ? 0 : alpha<<24|r<<16|g<<8|b;
                            if(alpha>100) area[4*(rows*y/h)+4*x/w]++;
                        }
                        Marshal.Copy(row,0,p,w);
                    }
                } finally {sheet.UnlockBits(data);}
                for(int i=0;i<area.Length;i++)
                    if(area[i]<w*h/800 || area[i]>.89*w*h/area.Length)
                        throw new InvalidDataException("Missing pose or opaque background in cell "+(i+1));
                sheet.Save(destination,ImageFormat.Png);
            }
        }
    }
}
'@
}
[GuestAtlas]::Import((Resolve-Path -LiteralPath $Source).Path,$target,$GreenScreen.IsPresent,$MagentaScreen.IsPresent,$hero)
Write-Output $target

