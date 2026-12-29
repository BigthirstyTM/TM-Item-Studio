using TM_Item_Studio.Models;

// Ordinary sequences still compare byte-for-byte. Signed GBX snapshots first
// validate their checksums, then compare all content without volatile save time.
internal static class GbxSnapshotComparison
{
    public static bool SnapshotEquals<T>(this IEnumerable<T> left, IEnumerable<T> right)
        => left is byte[] a && right is byte[] b
            ? CompareBytes(a, b)
            : left.SequenceEqual(right);

    private static bool CompareBytes(byte[] a, byte[] b)
    {
        return GbxContentSnapshot.ForComparison(a).SequenceEqual(GbxContentSnapshot.ForComparison(b));
    }
}
