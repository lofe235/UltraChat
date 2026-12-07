using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OnyxChat;

/// <summary>
/// Готовит фото профиля к загрузке: центр-кроп под нужную пропорцию,
/// уменьшение до разумного размера и JPEG, чтобы файл гарантированно
/// проходил серверный лимит.
/// </summary>
public static class ImageTools
{
    public static byte[] PrepareAvatar(string filePath) => Prepare(filePath, 1, 512, 86);

    public static byte[] PrepareBanner(string filePath) => Prepare(filePath, 3.0, 1280, 86);

    public static byte[] PrepareChatBackground(string filePath) => PrepareFit(filePath, 1600, 82);

    /// <summary>Фото для чата: без обрезки, только уменьшение до 1600 px.</summary>
    public static byte[] PrepareChatPhoto(string filePath) => PrepareFit(filePath, 1600, 86);

    private static byte[] PrepareFit(string filePath, int maxSide, int quality)
    {
        using var stream = File.OpenRead(filePath);
        var decoder = BitmapDecoder.Create(
            stream,
            BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad);

        var frame = decoder.Frames[0];
        BitmapSource output = frame;
        var longest = Math.Max(frame.PixelWidth, frame.PixelHeight);
        if (longest > maxSide)
        {
            var scale = (double)maxSide / longest;
            output = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
        }

        var encoder = new JpegBitmapEncoder { QualityLevel = quality };
        encoder.Frames.Add(BitmapFrame.Create(output));

        using var result = new MemoryStream();
        encoder.Save(result);
        return result.ToArray();
    }

    private static byte[] Prepare(string filePath, double aspect, int targetWidth, int quality)
    {
        using var stream = File.OpenRead(filePath);
        var decoder = BitmapDecoder.Create(
            stream,
            BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad);

        var frame = decoder.Frames[0];
        var sourceWidth = frame.PixelWidth;
        var sourceHeight = frame.PixelHeight;
        if (sourceWidth <= 0 || sourceHeight <= 0)
            throw new InvalidOperationException("Пустое изображение");

        // Центральный кроп под нужную пропорцию.
        var cropWidth = sourceWidth;
        var cropHeight = (int)Math.Round(sourceWidth / aspect);
        if (cropHeight > sourceHeight)
        {
            cropHeight = sourceHeight;
            cropWidth = (int)Math.Round(sourceHeight * aspect);
        }
        var x = Math.Max(0, (sourceWidth - cropWidth) / 2);
        var y = Math.Max(0, (sourceHeight - cropHeight) / 2);

        var cropped = new CroppedBitmap(frame, new System.Windows.Int32Rect(x, y, cropWidth, cropHeight));

        BitmapSource output = cropped;
        if (cropWidth > targetWidth)
        {
            var scale = (double)targetWidth / cropWidth;
            output = new TransformedBitmap(cropped, new ScaleTransform(scale, scale));
        }

        var encoder = new JpegBitmapEncoder { QualityLevel = quality };
        encoder.Frames.Add(BitmapFrame.Create(output));

        using var result = new MemoryStream();
        encoder.Save(result);
        return result.ToArray();
    }
}
