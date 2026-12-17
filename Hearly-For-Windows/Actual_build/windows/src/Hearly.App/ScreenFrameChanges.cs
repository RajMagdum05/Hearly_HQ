namespace Hearly.App;

// Compare full-resolution tiles so tiny text changes are visible even on large windows.
internal sealed class ScreenFrameChanges(int tolerance = 28, int tileSize = 48, int minimumChangedPixels = 3)
{
    private static readonly TimeSpan Settlement = TimeSpan.FromMilliseconds(450);
    private static readonly TimeSpan LargeTileSettlement = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan MotionHold = TimeSpan.FromSeconds(3);
    private Tile[] _tiles = [];
    private Guid _baseline;
    private int _columns, _rows, _width, _height;

    internal bool IsUseful(Guid baselineId, ReadOnlySpan<byte> baseline, ReadOnlySpan<byte> current,
        int width, int height, DateTimeOffset time)
    {
        if (_baseline != baselineId || _width != width || _height != height)
        {
            _baseline = baselineId;
            _width = width;
            _height = height;
            _columns = (width + tileSize - 1) / tileSize;
            _rows = (height + tileSize - 1) / tileSize;
            _tiles = new Tile[_columns * _rows];
        }
        if (baseline.SequenceEqual(current))
        {
            Array.Clear(_tiles);
            return false;
        }

        int stablePixels = 0;
        for (int row = 0; row < _rows; row++)
        for (int column = 0; column < _columns; column++)
        {
            int left = column * tileSize, top = row * tileSize;
            int index = row * _columns + column;
            ref var tile = ref _tiles[index];
            var change = Fingerprint(baseline, current, width, height, left, top);
            if (change.Fingerprint != tile.Change.Fingerprint)
            {
                if (tile.Change.Count >= 20)
                    MarkMotion(column, row, time + MotionHold);
                tile.Change = change;
                tile.FirstSeen = time;
            }
            if (tile.Change.Count >= minimumChangedPixels && time - tile.FirstSeen >= Settlement)
                stablePixels += tile.Change.Count;
        }

        // A sizeable stable change survives even while a presenter tile remains in motion.
        if (stablePixels >= Math.Max(1500, width * height / 12)) return true;
        return _tiles.Any(tile => tile.Change.Count >= minimumChangedPixels &&
            time - tile.FirstSeen >= (tile.Change.Count >= 120 ? LargeTileSettlement : Settlement) &&
            time >= tile.MotionUntil);
    }

    private void MarkMotion(int column, int row, DateTimeOffset until)
    {
        // Suppress the area around motion, including background just uncovered by a moving subject.
        const int margin = 4;
        for (int y = Math.Max(0, row - margin); y <= Math.Min(_rows - 1, row + margin); y++)
        for (int x = Math.Max(0, column - margin); x <= Math.Min(_columns - 1, column + margin); x++)
            _tiles[y * _columns + x].MotionUntil = until;
    }

    private Change Fingerprint(ReadOnlySpan<byte> baseline, ReadOnlySpan<byte> current,
        int width, int height, int left, int top)
    {
        int right = Math.Min(width, left + tileSize);
        int bottom = Math.Min(height, top + tileSize);
        int count = 0, minX = right, maxX = left, minY = bottom, maxY = top;
        ulong signature = 14695981039346656037UL;
        for (int y = top; y < bottom; y++)
        for (int x = left; x < right; x++)
        {
            int offset = (y * width + x) * 4;
            int blue = current[offset], green = current[offset + 1], red = current[offset + 2];
            if (Math.Abs(blue - baseline[offset]) < tolerance &&
                Math.Abs(green - baseline[offset + 1]) < tolerance &&
                Math.Abs(red - baseline[offset + 2]) < tolerance) continue;
            count++;
            minX = Math.Min(minX, x);
            maxX = Math.Max(maxX, x);
            minY = Math.Min(minY, y);
            maxY = Math.Max(maxY, y);
            signature = (signature ^ (uint)offset) * 1099511628211UL;
            signature = (signature ^ (uint)((blue >> 4) | ((green >> 4) << 4) | ((red >> 4) << 8))) * 1099511628211UL;
        }

        int changeWidth = maxX - minX + 1;
        int changeHeight = maxY - minY + 1;
        bool verticalCaret = changeWidth <= 3 && changeHeight >= 7 && count >= changeHeight * changeWidth * 3 / 4;
        return count == 0 || verticalCaret ? default : new(signature, count);
    }

    private struct Tile
    {
        internal Change Change;
        internal DateTimeOffset FirstSeen;
        internal DateTimeOffset MotionUntil;
    }

    private readonly record struct Change(ulong Fingerprint, int Count);
}
