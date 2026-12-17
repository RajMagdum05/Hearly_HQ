namespace Hearly.App;

internal static class ScreenFrameResize
{
    internal static byte[] Reduce(ReadOnlySpan<byte> source, int width, int height, int targetWidth, int targetHeight)
    {
        var output = new byte[targetWidth * targetHeight * 4];
        var columns = new (int Offset, int Next, int Weight)[targetWidth];
        for (int x = 0; x < targetWidth; x++)
        {
            var (first, second, weight) = Sample(x, width, targetWidth);
            columns[x] = (first * 4, second * 4, weight);
        }

        for (int y = 0; y < targetHeight; y++)
        {
            var (first, second, weight) = Sample(y, height, targetHeight);
            int top = first * width * 4;
            int bottom = second * width * 4;
            for (int x = 0; x < targetWidth; x++)
            {
                var (left, right, horizontal) = columns[x];
                int pixel = (y * targetWidth + x) * 4;
                for (int channel = 0; channel < 3; channel++)
                {
                    int upper = source[top + left + channel] * (256 - horizontal) + source[top + right + channel] * horizontal;
                    int lower = source[bottom + left + channel] * (256 - horizontal) + source[bottom + right + channel] * horizontal;
                    output[pixel + channel] = (byte)((upper * (256 - weight) + lower * weight + 32768) >> 16);
                }
                output[pixel + 3] = byte.MaxValue;
            }
        }
        return output;
    }

    private static (int First, int Second, int Weight) Sample(int index, int sourceSize, int targetSize)
    {
        double position = (index + .5) * sourceSize / targetSize - .5;
        int first = (int)position;
        return (first, Math.Min(first + 1, sourceSize - 1), (int)((position - first) * 256));
    }
}
