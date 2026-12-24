using System.Drawing;

namespace Chibi
{
    // All coordinates are pixels on the virtual desktop, including negative monitor origins.
    internal static class HudLayout
    {
        static int Clamp(int p,int min,int max)
        {
            if(max<min) return min+(max-min)/2;
            return p<min ? min : p>max ? max : p;
        }

        internal static Point Dock(Point desired,Size bar,Rectangle area,int inset,int hero,bool solo=false)
        {
            int x=Clamp(desired.X,area.Left+inset,area.Right-bar.Width-inset);
            int bottom=solo ? area.Bottom+inset/2 : area.Bottom-bar.Height-inset;
            // Reserve room for Nel's resting pose. On a short display keep the controls reachable.
            int top=System.Math.Min(area.Top+(int)System.Math.Ceiling(hero*1.3)+inset+4,bottom);
            return new Point(x,Clamp(desired.Y,top,bottom));
        }

        internal static Rectangle Caption(Rectangle area,Point center,int orb,int gap,int margin,Size note)
        {
            int away=orb+gap/2+margin;
            int left=center.X-away-note.Width, right=center.X+away;
            int x=left, y=center.Y-note.Height/2;
            if(left<area.Left+4)
            {
                if(right+note.Width<=area.Right-4) x=right;
                else
                {
                    // At high scaling neither side may fit. Keep both buttons clickable.
                    x=Clamp(center.X-note.Width/2,area.Left+4,area.Right-4-note.Width);
                    y=center.Y+(orb+1)/2+margin;
                    if(y+note.Height>area.Bottom-4) y=center.Y-(orb+1)/2-margin-note.Height;
                }
            }
            y=Clamp(y,area.Top+4,area.Bottom-4-note.Height);
            return new Rectangle(x,y,note.Width,note.Height);
        }
    }
}
