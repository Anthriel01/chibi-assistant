using System;
using System.Drawing;
using System.IO;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Chibi
{
    internal static class Style
    {
        public static readonly Color Ink=Color.FromArgb(41,36,40), Cream=Color.FromArgb(255,248,231),
            Clay=Color.FromArgb(238,104,69), Quiet=Color.FromArgb(202,191,186), Slate=Color.FromArgb(63,55,59),
            Edge=Color.FromArgb(124,106,104);
        public const string MicGlyph="\uE720", CrossGlyph="\uE711";
        public static Button Button(Control form,string text,int x,int y,int w,int h,EventHandler click)
        {
            var b=new QuietButton {Text=text,Bounds=new Rectangle(x,y,w,h),FlatStyle=FlatStyle.Flat,
                BackColor=Ink,ForeColor=Cream,Cursor=Cursors.Hand,UseVisualStyleBackColor=false};
            b.FlatAppearance.BorderSize=0;
            b.FlatAppearance.MouseOverBackColor=Ink;
            b.FlatAppearance.MouseDownBackColor=Ink;
            b.Click+=click; form.Controls.Add(b); return b;
        }
        class QuietButton : Button
        {
            protected override bool ShowFocusCues { get { return false; } }
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(BackColor);
                var ink=Enabled ? ForeColor : Quiet;
                if(ClientRectangle.Contains(PointToClient(Cursor.Position)) && Enabled)
                    ink=ControlPaint.Light(ink,.4f);
                TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,ink,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
            }
        }

        // Only the straight middle is a native edit surface. The soft edges stay in a
        // per-pixel alpha layer behind it, so there is no binary Region mask.
        public static Bitmap Backplate(int width,int height)
        {
            var b=new Bitmap(width,height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(b))
            using(var path=new GraphicsPath())
            using(var fill=new SolidBrush(Ink))
            using(var edge=new Pen(Edge,1.25f))
            {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                int d=height-4;
                path.AddArc(2,2,d,d,90,180);
                path.AddArc(width-d-2,2,d,d,270,180);
                path.CloseFigure();
                g.FillPath(fill,path);
                g.DrawPath(edge,path);
            }
            return b;
        }
    }
}
