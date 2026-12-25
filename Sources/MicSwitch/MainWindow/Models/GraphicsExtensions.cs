using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace MicSwitch.MainWindow.Models
{
    internal static class GraphicsExtensions
    {
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static byte[] ToBytes(this Icon icon)
        {
            if (icon == null)
            {
                return null;
            }
            using MemoryStream ms = new MemoryStream();
            icon.Save(ms);
            return ms.ToArray();
        }

        public static Icon ToIcon(this byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
            {
                return null;
            }
            using MemoryStream ms = new MemoryStream(bytes);
            return new Icon(ms);
        }
        
        public static Bitmap ToBitmap(this byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
            {
                return null;
            }
            using MemoryStream ms = new MemoryStream(bytes);
            return new Bitmap(ms);
        }
        
        public static BitmapSource ToImageSource(this Bitmap icon)
        {
            if (icon == null)
            {
                return null;
            }

            // GetHicon allocates a new HICON that CreateBitmapSourceFromHIcon does not take ownership of,
            // so it must be destroyed explicitly to avoid leaking GDI handles.
            IntPtr hIcon = icon.GetHicon();
            try
            {
                return Imaging.CreateBitmapSourceFromHIcon(
                    hIcon,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }
        
        public static BitmapImage ToBitmapImage(this byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                return null;
            }
            var result = new BitmapImage();
            using MemoryStream ms = new MemoryStream(data);
            result.BeginInit();
            // OnLoad decodes the image during EndInit, so the stream is not needed afterwards and can be disposed
            result.CacheOption = BitmapCacheOption.OnLoad;
            result.StreamSource = ms;
            result.EndInit();
            return result;
        }
        
        public static BitmapSource ToImageSource(this Icon icon)
        {
            if (icon == null)
            {
                return null;
            }

            BitmapSource imageSource = Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());

            return imageSource;
        }

        public static byte[] ToBytes(this Bitmap bitmap)
        {
            if (bitmap == null)
            {
                return null;
            }
            using var memoryStream = new MemoryStream();
            bitmap.Save(memoryStream, ImageFormat.Png);
            return memoryStream.ToArray();
        }
        
        public static Bitmap ToBitmap(this BitmapSource bitmapImage)
        {
            if (bitmapImage == null)
            {
                return null;
            }
            
            using var outStream = new MemoryStream();
            BitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bitmapImage));
            enc.Save(outStream);
            outStream.Position = 0;
            // The copy is returned so that it is not tied to the (disposed) stream;
            // the intermediate bitmap must be disposed to avoid leaking GDI resources.
            using var bitmap = new Bitmap(outStream);
            return new Bitmap(bitmap);
        }

        /// <summary>
        /// Converts a <see cref="BitmapSource"/> to an <see cref="Icon"/> without leaking GDI handles:
        /// the icon image data is copied out of a temporary handle-based icon and the temporary HICON
        /// is explicitly destroyed. The returned icon owns an independent copy of the image data.
        /// </summary>
        public static Icon ToIcon(this BitmapSource bitmapImage)
        {
            if (bitmapImage == null)
            {
                return null;
            }

            using Bitmap bitmap = bitmapImage.ToBitmap();
            IntPtr hIcon = bitmap.GetHicon();
            try
            {
                Icon handleIcon = Icon.FromHandle(hIcon);
                byte[] iconBytes;
                using (MemoryStream ms = new MemoryStream())
                {
                    handleIcon.Save(ms);
                    iconBytes = ms.ToArray();
                }
                // The handle-based icon must never be disposed or finalized against hIcon:
                // the handle is owned by us and destroyed below.
                GC.SuppressFinalize(handleIcon);
                return iconBytes.ToIcon();
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }
    }
}