using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.Configuration;

namespace OnlineChatRoomWinClient.Infrastructure
{
    /// <summary>
    /// 发送前整理图片：白名单之外的格式一律转码，白名单内的超大图缩到最长边 MaxDimension 重编，
    /// 小图原样保留。压缩参数来自 appsettings.json 的 ImageCompression 节。
    ///
    /// 为什么要转码而不是直接发：图片还要在另外两个端显示——浏览器和 Android。
    /// HEIC/HEIF/AVIF/TIFF/图标这类格式，浏览器那端根本不吃；而本机装了 WIC 解码器时
    /// 预览得好好的，坏图只在别人那边显形。所以判断"能不能直接发"用白名单而不是黑名单：
    /// 类型认不出来统统转码，转不了就不发。三端（Vue / Android / 本端）保持同一套规则。
    /// </summary>
    public static class ImageCompressor
    {
        private static readonly IConfiguration Configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
            .Build();

        private static int ThresholdBytes => GetInt("ImageCompression:ThresholdBytes", 256 * 1024);
        private static int MaxDimension => GetInt("ImageCompression:MaxDimension", 1600);
        private static int Quality => GetInt("ImageCompression:Quality", 80);

        /// <summary>浏览器和 Android 的解码器都认、本端 WIC 也能解的格式，可以直接透传。</summary>
        private static readonly string[] PassThroughTypes = { "image/jpeg", "image/png", "image/gif", "image/bmp" };

        /// <summary>
        /// 整理成要发出去的字节与 MIME。
        /// </summary>
        /// <param name="contentType">按扩展名猜出来的 MIME，猜不到时传 application/octet-stream 即可，按未知处理。</param>
        /// <returns>null 表示本端 WIC 也解不开这份数据，转不成另外两端认得的格式，调用方应当拒发。</returns>
        public static (byte[] Data, string ContentType)? PrepareForSend(byte[] data, string contentType)
        {
            // 别名先归一化：image/jpg 和 image/pjpeg 是同一份 JPEG 数据的老写法，
            // 原样写进 MIME 发给按类型分派的端，对面未必认得这两个名字
            var type = contentType.ToLowerInvariant() switch
            {
                "image/jpg" or "image/pjpeg" => "image/jpeg",
                var other => other
            };

            if (PassThroughTypes.Contains(type))
            {
                if (data.Length <= ThresholdBytes) return (data, type);
                // 格式本身另外两端认得，只是太大要压；万一解不开就退回原样，原样发出去对面照样显示得出来
                return EncodeAsImage(data) ?? (data, type);
            }

            // HEIC / WEBP / TIFF / ICO / 未知类型：只能转码，转不了就不发
            return EncodeAsImage(data);
        }

        /// <summary>
        /// 解码 → 需要时缩到最长边 MaxDimension → 编码。带透明通道的输 PNG，其余输 JPEG。
        /// 解不开或编码失败返回 null。
        /// </summary>
        private static (byte[] Data, string ContentType)? EncodeAsImage(byte[] data)
        {
            try
            {
                using var input = new MemoryStream(data);
                var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var frame = decoder.Frames[0];

                var scale = Math.Min(1.0, (double)MaxDimension / Math.Max(frame.PixelWidth, frame.PixelHeight));
                BitmapSource source = scale < 1.0
                    ? new TransformedBitmap(frame, new ScaleTransform(scale, scale))
                    : frame;

                // JPEG 编码器不写 alpha，透明区会被填成底色，图标和贴纸就糊了；
                // 真带透明像素就改走 PNG，它同样三端都能显示，只是体积大一些
                var keepAlpha = HasTransparency(source);
                BitmapEncoder encoder = keepAlpha
                    ? new PngBitmapEncoder()
                    : new JpegBitmapEncoder { QualityLevel = Quality };
                encoder.Frames.Add(BitmapFrame.Create(source));

                using var output = new MemoryStream();
                encoder.Save(output);
                return (output.ToArray(), keepAlpha ? "image/png" : "image/jpeg");
            }
            catch
            {
                // 解不开一律报 null，不在这里偷偷退回原图：要不要拿原图顶上去由调用方按来源格式决定
                return null;
            }
        }

        /// <summary>
        /// 逐像素扫 alpha，只要有一个像素半透明/全透明就认定这张图需要保透明通道。
        /// 不看源格式也不看解码后的像素格式：同一份 PNG 也可能全不透明，那样输 PNG 只是白占体积。
        /// </summary>
        private static bool HasTransparency(BitmapSource source)
        {
            var bgra = PixelFormats.Bgra32.Equals(source.Format)
                ? source
                : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

            var stride = bgra.PixelWidth * 4;
            var pixels = new byte[stride * bgra.PixelHeight];
            bgra.CopyPixels(pixels, stride, 0);

            for (var i = 3; i < pixels.Length; i += 4)
            {
                if (pixels[i] != 255) return true;
            }
            return false;
        }

        private static int GetInt(string key, int fallback) =>
            int.TryParse(Configuration[key], out var value) ? value : fallback;
    }
}
