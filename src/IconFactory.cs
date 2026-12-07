using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace IPadAudioBridge
{
    public static class IconFactory
    {
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

        public static Icon CreateAppIcon(BridgeState state)
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                // Rounded dark badge background
                Color bgColor = Color.FromArgb(30, 34, 46);
                using (GraphicsPath bgPath = CreateRoundedRect(new Rectangle(1, 1, 29, 29), 7))
                using (SolidBrush bgBrush = new SolidBrush(bgColor))
                {
                    g.FillPath(bgBrush, bgPath);
                }

                // Accent ring color by state
                Color accentColor;
                switch (state)
                {
                    case BridgeState.Connected:
                        accentColor = Color.FromArgb(34, 197, 94); // Emerald green
                        break;
                    case BridgeState.Connecting:
                    case BridgeState.Reconnecting:
                        accentColor = Color.FromArgb(245, 158, 11); // Amber
                        break;
                    default:
                        accentColor = Color.FromArgb(99, 102, 241); // Indigo
                        break;
                }

                // Headphones headband arc
                using (Pen bandPen = new Pen(Color.FromArgb(238, 242, 255), 2.6f))
                {
                    bandPen.StartCap = LineCap.Round;
                    bandPen.EndCap = LineCap.Round;
                    g.DrawArc(bandPen, 7, 7, 17, 17, 180, 180);
                }

                // Left & right ear cups
                using (SolidBrush cupBrush = new SolidBrush(accentColor))
                {
                    g.FillRectangle(cupBrush, 6, 15, 4.5f, 8.5f);
                    g.FillRectangle(cupBrush, 20.5f, 15, 4.5f, 8.5f);
                }

                // Small sound wave dot in center when connected
                if (state == BridgeState.Connected)
                {
                    using (SolidBrush dotBrush = new SolidBrush(Color.FromArgb(34, 197, 94)))
                    {
                        g.FillEllipse(dotBrush, 13.5f, 17.5f, 4.5f, 4.5f);
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon tempIcon = Icon.FromHandle(hIcon))
                    {
                        return (Icon)tempIcon.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
        {
            int diameter = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
