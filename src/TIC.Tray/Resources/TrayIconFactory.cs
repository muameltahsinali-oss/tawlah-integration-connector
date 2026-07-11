using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace TIC.Tray.Resources;

public static class TrayIconFactory
{
    public static Icon CreateIcon(Color color, string letter = "T")
    {
        using var bitmap = new Bitmap(32, 32);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(Color.Transparent);
        using var brush = new SolidBrush(color);
        graphics.FillEllipse(brush, 1, 1, 30, 30);
        using var font = new Font("Segoe UI", 13, FontStyle.Bold, GraphicsUnit.Pixel);
        using var textBrush = new SolidBrush(Color.White);
        var size = graphics.MeasureString(letter, font);
        graphics.DrawString(letter, font, textBrush, (32f - size.Width) / 2f, (32f - size.Height) / 2f - 1f);
        var handle = bitmap.GetHicon();
        var icon = Icon.FromHandle(handle);
        return (Icon)icon.Clone();
    }

    public static void DestroyIcon(Icon icon)
    {
        if (icon.Handle != IntPtr.Zero)
        {
            NativeDestroyIcon(icon.Handle);
        }

        icon.Dispose();
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool NativeDestroyIcon(IntPtr handle);
}
