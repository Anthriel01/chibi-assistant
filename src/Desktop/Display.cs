using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Chibi
{
    // Reuse the desktop artwork. Only state changes (not typing or dragging) need a new HICON.
    internal sealed class TrayControl : IDisposable
    {
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        internal readonly NotifyIcon Button=new NotifyIcon();
        Bitmap current;
        Icon owned;

        public TrayControl(ContextMenuStrip menu,MouseEventHandler press)
        {
            Button.ContextMenuStrip=menu;
            Button.MouseDown+=press;
        }
        public void Update(Bitmap picture,string hint)
        {
            if(current!=picture)
            {
                var handle=picture.GetHicon();
                Icon next;
                try { using(var borrowed=Icon.FromHandle(handle)) next=(Icon)borrowed.Clone(); }
                finally { DestroyIcon(handle); }
                var old=owned;
                Button.Icon=owned=next;
                current=picture;
                if(old!=null) old.Dispose();
            }
            hint=hint.Replace('\n',' ');
            if(hint.Length>63) hint=hint.Substring(0,62)+"…";
            if(Button.Text!=hint) Button.Text=hint;
            if(!Button.Visible) Button.Visible=true;
        }
        public void Hide() { Button.Visible=false; }
        public void Dispose()
        {
            Button.Dispose();
            if(owned!=null) owned.Dispose();
        }
    }

    internal sealed partial class Dock
    {
        bool inTray=true,barHidden,pinned=true;
        Point dockOrigin;
        TrayControl trayMic,trayText;
        readonly ToolStripMenuItem barItem=new ToolStripMenuItem(),pinItem=new ToolStripMenuItem(),
            assistantItem=new ToolStripMenuItem(),trayItem=new ToolStripMenuItem("Bildirim alanı"),
            desktopItem=new ToolStripMenuItem("Karakterin altı");
        string DisplayFile { get { return Path.Combine(Path.GetDirectoryName(settings),"display.txt"); } }

        void InitDisplay()
        {
            dockOrigin=Location;
            trayMic=new TrayControl(menu,delegate(object sender,MouseEventArgs e) {
                // NotifyIcon raises MouseDown for both presses, including the double-click message.
                if(e.Button==MouseButtons.Left) Tap(sender,e);
            });
            trayText=new TrayControl(menu,delegate(object sender,MouseEventArgs e) {
                if(e.Button==MouseButtons.Left && e.Clicks==1) Toggle(!open);
            });
            try
            {
                if(File.Exists(DisplayFile))
                {
                    var lines=File.ReadAllLines(DisplayFile);
                    inTray=Array.IndexOf(lines,"desktop")<0;
                    barHidden=Array.IndexOf(lines,"hidden")>=0;
                    pinned=Array.IndexOf(lines,"unpinned")<0;
                }
            }
            catch(IOException) {}
            catch(UnauthorizedAccessException) {}
            ApplyPin();
        }

        void AddDisplayMenu()
        {
            var location=new ToolStripMenuItem("Bar konumu");
            location.DropDownItems.Add(trayItem);
            location.DropDownItems.Add(desktopItem);
            trayItem.Click+=delegate { SetBar(true,false); };
            desktopItem.Click+=delegate { SetBar(false,false); };
            barItem.Click+=delegate { SetBar(inTray,!barHidden); };
            pinItem.Click+=delegate { pinned=!pinned; ApplyPin();SaveDisplay(); };
            assistantItem.Click+=delegate { SetHidden(!hidden); };
            menu.Items.Add(barItem);
            menu.Items.Add(location);
            menu.Items.Add(pinItem);
            menu.Items.Add(new ToolStripSeparator());
            UpdateDisplayMenu();
        }

        void ApplyPin()
        {
            plate.TopMost=pinned;
            TopMost=pinned;
            stage.Pinned=pinned;
            micOrb.Window.TopMost=textOrb.Window.TopMost=caption.TopMost=pinned;
            if(tube!=null) tube.TopMost=pinned;
        }

        void UpdateDisplayMenu()
        {
            pinItem.Text=pinned ? "Sabitlemeyi kaldır (Unpin)" : "En öne sabitle (Pin)";
            barItem.Text=barHidden || hidden ? "Barı göster" : "Barı gizle";
            trayItem.Checked=inTray;
            desktopItem.Checked=!inTray;
            assistantItem.Text=hidden ? "Asistanı göster" : "Asistanı gizle";
        }

        void SaveDisplay()
        {
            UpdateDisplayMenu();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(settings));
                File.WriteAllLines(DisplayFile,new[]{inTray ? "tray" : "desktop",barHidden ? "hidden" : "visible",
                    pinned ? "pinned" : "unpinned"});
            }
            catch(IOException) { Badge("Görünüm yalnızca bu oturumda geçerli"); }
            catch(UnauthorizedAccessException) { Badge("Görünüm yalnızca bu oturumda geçerli"); }
        }

        void SetBar(bool trayMode,bool hide)
        {
            if(hide) Off();
            open=false;
            HideHud();
            inTray=trayMode;
            barHidden=hide;
            if(hidden && !hide) SetHidden(false);
            else Reposition(dockOrigin);
            SaveDisplay();
        }

        // The editor opens on the monitor that owns the notification area. It never moves the hero.
        void PlaceTrayEditor()
        {
            var area=Screen.FromPoint(Cursor.Position).WorkingArea;
            Location=HudLayout.Dock(new Point(area.Right-Width-2*inset,area.Bottom-Height-2*inset),
                Size,area,inset,0);
            if(Visible || beam.Enabled) PlaceHud();
        }
    }
}
