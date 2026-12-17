namespace FlowBot.Core;

public static class ImageSimilarity
{
    public static bool IsMatch(ReadOnlySpan<int> actual, ReadOnlySpan<int> expected, int similarityPercent, CancellationToken cancellationToken = default)
    {
        if (actual.Length == 0 || actual.Length != expected.Length)
        {
            throw new ArgumentException("比较图片的尺寸必须相同且不能为空。");
        }
        if (similarityPercent is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(similarityPercent));
        }

        long difference = 0;
        for (var i = 0; i < actual.Length; i++)
        {
            if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested();
            difference += Math.Abs(((actual[i] >> 16) & 255) - ((expected[i] >> 16) & 255));
            difference += Math.Abs(((actual[i] >> 8) & 255) - ((expected[i] >> 8) & 255));
            difference += Math.Abs((actual[i] & 255) - (expected[i] & 255));
        }

        return difference * 100L <= (long)actual.Length * 255 * 3 * (100 - similarityPercent);
    }
}
