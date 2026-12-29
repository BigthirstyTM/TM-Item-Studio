using GBX.NET;
using GBX.NET.Engines.GameData;
using TM_Item_Studio.Models;

Gbx.LZO = new GBX.NET.LZO.MiniLZO();
var node = new CGameItemPlacementParam { CubeSize = 3 };
node.CreateChunk<CGameItemPlacementParam.Chunk2E020000>();
byte[] Save(GbxCompression compression)
{
    using var output = new MemoryStream();
    new Gbx<CGameItemPlacementParam>(node) { BodyCompression = compression }.Save(output);
    return output.ToArray();
}
void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

var first = Save(GbxCompression.Uncompressed);
Thread.Sleep(5); // exercise a distinct timestamp in the real writer
var second = Save(GbxCompression.Uncompressed);
var original = first.ToArray();
Require(Gbx.ValidateSignature(new MemoryStream(first)).IsValid, "Writer signature is invalid");
Require(!first.SequenceEqual(second), "Fixture must exercise different save metadata");
Require(first.SnapshotEquals(second), "Unchanged content differs across save timestamps");
Require(first.SnapshotEquals(Save(GbxCompression.Compressed)), "Compression changed content identity");
Require(first.SequenceEqual(original), "Comparison modified the original signed export");
Require(Gbx.ValidateSignature(new MemoryStream(first)).IsValid, "Comparison damaged the signature");
node.CubeSize = 4;
var edited = Save(GbxCompression.Uncompressed);
Require(!first.SnapshotEquals(edited), "A genuine model edit was ignored");
var damaged = first.ToArray(); damaged[^40] ^= 1;
try { GbxContentSnapshot.ForComparison(damaged); throw new Exception("Corrupt signature accepted"); }
catch (InvalidDataException) { }
var originalContent = GbxContentSnapshot.ForComparison(first);
var editedContent = GbxContentSnapshot.ForComparison(edited);
var changedField = Enumerable.Range(0, originalContent.Length).First(i => originalContent[i] != editedContent[i]);
var changedBody = first.ToArray(); changedBody[changedField] ^= 1;
try { GbxContentSnapshot.ForComparison(changedBody); throw new Exception("Corrupt content accepted"); }
catch (InvalidDataException) { }
try { GbxContentSnapshot.ForComparison([(byte)'G', (byte)'B', (byte)'X']); throw new Exception("Truncated header accepted"); }
catch (InvalidDataException) { }
Require(new byte[] { 1, 2, 3 }.SnapshotEquals(new byte[] { 1, 2, 3 }), "Ordinary arrays changed");
Require(!new byte[] { 1, 2, 3 }.SnapshotEquals(new byte[] { 1, 2, 4 }), "Ordinary array edits ignored");
Console.WriteLine("PASS timestamp-independent comparisons, compression, real edits, checksum rejection and unchanged signed exports");
