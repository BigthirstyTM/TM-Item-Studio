using GBX.NET;
using GBX.NET.Components;
using GBX.NET.Engines.GameData;
using GBX.NET.Engines.Meta;
using GBX.NET.Engines.MetaNotPersistent;
using GBX.NET.Engines.MwFoundations;
using GBX.NET.Engines.Plug;
using TM_Item_Studio.Models;

// All fixtures are constructed here; no game assets or private files are required.
Gbx.LZO = new GBX.NET.LZO.MiniLZO();

if (args.Length > 0 && args[0] == "--inspect")
{
    foreach (var path in args.Skip(1))
    {
        var originalBytes = File.ReadAllBytes(path);
        var document = Gbx.Parse<CGameItemModel>(new MemoryStream(originalBytes));
        var item = document.Node;
        var source = ItemVariantSource.FromFile(Path.GetFileNameWithoutExtension(path), document, originalBytes)[0];
        Console.WriteLine($"{Path.GetFileName(path)}");
        Console.WriteLine($"  Ident.Id: {item.Ident?.Id ?? "<empty>"}");
        Console.WriteLine($"  Ident.Author: {item.Ident?.Author ?? "<empty>"}");
        Console.WriteLine($"  Ident.Collection: {item.Ident?.Collection.ToString() ?? "<empty>"}");
        Console.WriteLine($"  ItemType: {item.ItemType}");
        Console.WriteLine($"  ArchetypeRef: {item.ArchetypeRef ?? "<empty>"}");
        Console.WriteLine($"  Name: {item.Name ?? "<empty>"}");
        Console.WriteLine($"  PageName: {item.PageName ?? "<empty>"}");
        Console.WriteLine($"  CatalogPosition: {item.CatalogPosition}");
        Console.WriteLine($"  IsInternal: {item.IsInternal}");
        Console.WriteLine($"  Entity model: {item.EntityModel?.GetType().Name ?? "<empty>"}");
        Console.WriteLine($"  Byte-exact round-trip: {source.SerializationWarning is null}");
    }
    return;
}

if (args.Length > 0 && args[0] == "--inspect-scene")
{
    foreach (var path in args.Skip(1))
    {
        var document = Gbx.Parse<CGameItemModel>(path);
        var sceneResult = ItemScene.Build(document.Node, 0);
        var scene = sceneResult.Preview;
        Console.WriteLine(Path.GetFileName(path));
        Console.WriteLine($"  Nodes: {scene.Nodes.Count}; geometry: {scene.Geometry.Count}; materials: {scene.Materials.Count}; mappings: {scene.Mappings.Count}; lights: {scene.Lights.Count}; collisions: {scene.Collisions.Count}");
        foreach (var node in scene.Nodes)
            Console.WriteLine($"  NODE [{node.State}] {node.Kind}: {node.Type} ({node.Path})");
        foreach (var material in scene.Materials)
            Console.WriteLine($"  MATERIAL [{material.State}] {material.Representation}: {material.Name ?? "<unnamed>"} ({material.Path})");
        foreach (var solid in sceneResult.Handles.Sources.Values.OfType<CPlugSolid2Model>())
        {
            foreach (var material in solid.CustomMaterials ?? [])
            {
                if (material is null) continue;
                var fields = material.GetType().GetProperties()
                    .Where(property => property.CanRead && property.GetIndexParameters().Length == 0)
                    .Select(property => $"{property.Name}={FormatValue(property.GetValue(material))}");
                Console.WriteLine($"  CUSTOM MATERIAL: {string.Join("; ", fields)}");
                if (material.MaterialUserInst is { } instance)
                {
                    var instanceFields = instance.GetType().GetProperties()
                        .Where(property => property.CanRead && property.GetIndexParameters().Length == 0)
                        .Select(property => $"{property.Name}={FormatValue(property.GetValue(instance))}");
                    Console.WriteLine($"  MATERIAL INSTANCE: {string.Join("; ", instanceFields)}");
                }
            }
        }
        foreach (var mapping in scene.Mappings)
            Console.WriteLine($"  MAPPING [{mapping.State}] visual {mapping.VisualIndex} -> material {mapping.MaterialIndex}, LOD {mapping.LodMask} ({mapping.Path})");
        foreach (var light in scene.Lights)
            Console.WriteLine($"  LIGHT [{light.State}] model {light.ModelIndex?.ToString() ?? "<direct>"}, socket {light.SocketIndex?.ToString() ?? "<none>"}, position {Format(light.Position)} ({light.Path})");
        foreach (var collision in scene.Collisions)
            Console.WriteLine($"  COLLISION [{collision.State}] {collision.Representation} ({collision.Path})");
        foreach (var diagnostic in scene.Diagnostics)
            Console.WriteLine($"  DIAGNOSTIC [{diagnostic.State}] {diagnostic.Code}: {diagnostic.Message} ({diagnostic.Path})");
    }
    return;
}

var passed = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    passed++;
}

Gbx<CGameItemModel> Document(CMwNod? root, string name = "Fixture")
{
    var item = new CGameItemModel { EntityModel = root, Name = name, ItemType = CGameItemModel.EItemType.Ornament };
    item.CreateChunk<CGameItemModel.HeaderChunk2E002000>();
    item.CreateChunk<CGameItemModel.Chunk2E002019>().Version = 15;
    item.CreateChunk<CGameCtnCollector.Chunk2E00100C>();
    return new Gbx<CGameItemModel>(item);
}

foreach (var invalid in new[] { Document(null) })
{
    try
    {
        ItemExportValidator.EnsureGameReady(invalid.Node);
        throw new Exception("Expected game-readiness refusal");
    }
    catch (InvalidOperationException)
    {
        Check(true, "Missing entity model must be refused");
    }
}

byte[] Save(Action<Stream> save)
{
    using var stream = new MemoryStream();
    save(stream);
    return stream.ToArray();
}

Gbx<CGameItemModel> Reopen(byte[] bytes) => Gbx.Parse<CGameItemModel>(new MemoryStream(bytes));
string Format(float[]? values) => values is null ? "<unresolved>" : string.Join(",", values.Select(value => value.ToString("G9", System.Globalization.CultureInfo.InvariantCulture)));
string FormatValue(object? value) => value switch
{
    null => "<null>",
    string text => string.IsNullOrEmpty(text) ? "<empty>" : text,
    Array array => $"{array.GetType().GetElementType()?.Name ?? "value"}[{array.Length}]",
    _ => value.ToString() ?? value.GetType().Name
};
byte[] SaveDoc(Gbx<CGameItemModel> file) => Save(output => file.Save(output));
NPlugItem_SVariantList ListOf(params NPlugItem_SVariant[] variants) => new() { Version = 1, Variants = variants };
NPlugItem_SVariant Tagged(CMwNod? model) => new()
{
    EntityModel = model,
    Tags = [new("surface", "road"), new("weather", "wet")],
    HiddenInManualCycle = true
};

// Selection is a view, and exporting that view preserves the complete file.
var original = Document(ListOf(Tagged(new CPlugPrefab()), new NPlugItem_SVariant { EntityModel = new CPlugStaticObjectModel() }));
var parsed = Reopen(SaveDoc(original));
var root = parsed.Node.EntityModel;
var sources = ItemVariantSource.FromFile("two", parsed);
Check(sources.Count == 2, "Both variants must be available");
Check(sources[1].FileName == "two" && sources[1].VariantNumber == 2 && sources[1].Name == "two 2", "Compact labels must retain complete file/variant identity");
Check(sources[1].PreviewRoot is CPlugStaticObjectModel, "Non-prefab preview must use its actual entity");
Check(ReferenceEquals(parsed.Node.EntityModel, root), "Selecting a preview must not replace the root");
var saved = Reopen(Save(sources[1].Save));
var savedList = (NPlugItem_SVariantList)saved.Node.EntityModel!;
Check(savedList.Version == 1 && savedList.Variants!.Length == 2, "Save must preserve list version/count");
Check(savedList.Variants![0].Tags.GetValueOrDefault("surface") == "road" && savedList.Variants[0].Tags.GetValueOrDefault("weather") == "wet", "Tags must round-trip");
Check(savedList.Variants[0].HiddenInManualCycle, "Hidden flag must round-trip");
Check(savedList.Variants[1].EntityModel is CPlugStaticObjectModel, "Non-prefab entity must round-trip");

var sharedModel = new CPlugPrefab();
var versionZero = new NPlugItem_SVariantList { Version = 0, Variants = [new() { EntityModel = sharedModel }, new() { EntityModel = sharedModel }] };
var zeroViews = ItemVariantSource.FromFile("version-zero", Reopen(SaveDoc(Document(versionZero))));
var zeroSaved = (NPlugItem_SVariantList)Reopen(Save(zeroViews[1].Save)).Node.EntityModel!;
Check(zeroSaved.Version == 0, "Ordinary export must not upgrade a version-zero list");
Check(ReferenceEquals(zeroSaved.Variants![0].EntityModel, zeroSaved.Variants[1].EntityModel), "Shared entity references must remain shared");

// Single, empty and null-reference variants retain their authored representation.
foreach (var list in new[] { ListOf(Tagged(new CPlugPrefab())), ListOf(), ListOf(Tagged(null)) })
{
    var doc = Reopen(SaveDoc(Document(list)));
    var views = ItemVariantSource.FromFile("boundary", doc);
    Check(views.Count == Math.Max(1, list.Variants!.Length), "Document must remain accessible at the zero/one boundary");
    var result = (NPlugItem_SVariantList)Reopen(Save(views[0].Save)).Node.EntityModel!;
    Check(result.Variants!.Length == list.Variants.Length, "Empty/single/null entry count must survive");
    if (list.Variants.Length > 0) Check(result.Variants[0].HiddenInManualCycle, "Single/null variant flags must survive");
}

// External references are retained even when the dependency isn't loaded locally.
var referenceTable = new GbxRefTable { AncestorLevel = 1 };
var external = Tagged(null);
external.References.EntityModel.Descriptor = new GbxRefTableFile(referenceTable, 0, true, "Includes/External.Prefab.Gbx");
var externalDoc = Reopen(SaveDoc(new ReferencedFixture(Document(ListOf(external)).Node, referenceTable)));
var externalViews = ItemVariantSource.FromFile("external", externalDoc);
Check(externalViews.Count == 1 && externalViews[0].PreviewRoot is null, "Unresolved reference must still be selectable");
var externalSaved = Reopen(Save(externalViews[0].Save));
var externalVariant = ((NPlugItem_SVariantList)externalSaved.Node.EntityModel!).Variants![0];
Check(externalVariant.References.EntityModel.File?.FilePath.Replace('\\', '/') == "Includes/External.Prefab.Gbx", "External path must survive export");
Check(externalVariant.HiddenInManualCycle && externalVariant.Tags.GetValueOrDefault("weather") == "wet", "External variant metadata must survive");
Check(externalSaved.RefTable?.AncestorLevel == 1, "External reference base must survive export");

// Combining is explicit, preserves per-variant data, and uses the first document's metadata.
var second = Reopen(SaveDoc(Document(new CPlugStaticObjectModel(), "Second")));
var combinedSources = sources.Concat(ItemVariantSource.FromFile("second", second)).ToArray();
var combined = Reopen(Save(output => ItemVariantSource.SaveCombined(combinedSources, output)));
var combinedList = (NPlugItem_SVariantList)combined.Node.EntityModel!;
Check(combined.Node.Name == "Fixture", "First file must supply item metadata");
Check(combinedList.Version == 1 && combinedList.Variants!.Length == 3, "Combine must retain all three entries");
Check(combinedList.Variants![0].HiddenInManualCycle && combinedList.Variants[0].Tags.GetValueOrDefault("surface") == "road", "Combine must retain flags and tags");
Check(combinedList.Variants[1].EntityModel is CPlugStaticObjectModel && combinedList.Variants[2].EntityModel is CPlugStaticObjectModel, "Combine must retain non-prefab entities and order");
Check(ReferenceEquals(parsed.Node.EntityModel, root), "Successful combine must restore source root");
Check(Reopen(Save(sources[0].Save)).Node.EntityModel is NPlugItem_SVariantList { Variants.Length: 2 }, "Normal export after combine must still save original file");

try
{
    using var failing = new FailingStream();
    ItemVariantSource.SaveCombined(combinedSources, failing);
    throw new Exception("Expected output failure");
}
catch (IOException)
{
    Check(ReferenceEquals(parsed.Node.EntityModel, root), "Failed output must restore source root");
}

try
{
    ItemVariantSource.SaveCombined(externalViews.Concat(ItemVariantSource.FromFile("second", second)).ToArray(), new MemoryStream());
    throw new Exception("Expected unresolved-dependency combine refusal");
}
catch (InvalidOperationException)
{
    Check(externalDoc.Node.EntityModel is NPlugItem_SVariantList, "Rejected combination must leave document intact");
}

foreach (var unsupported in new[] { Document(ListOf()), Document(null) })
{
    var unsupportedRoot = unsupported.Node.EntityModel;
    using var output = new MemoryStream();
    try
    {
        ItemVariantSource.SaveCombined(ItemVariantSource.FromFile("unsupported", unsupported).Concat(ItemVariantSource.FromFile("second", second)).ToArray(), output);
        throw new Exception("Expected unsupported combination refusal");
    }
    catch (InvalidOperationException)
    {
        Check(output.Length == 0 && ReferenceEquals(unsupportedRoot, unsupported.Node.EntityModel), "Refused input must not be omitted or partially written");
    }
}

if (args.Length == 2 && args[0] == "--fixtures")
{
    Directory.CreateDirectory(args[1]);
    File.WriteAllBytes(Path.Combine(args[1], "two.Item.Gbx"), SaveDoc(original));
    File.WriteAllBytes(Path.Combine(args[1], "single.Item.Gbx"), SaveDoc(Document(ListOf(Tagged(new CPlugPrefab())))));
    File.WriteAllBytes(Path.Combine(args[1], "second.Item.Gbx"), SaveDoc(second));
}
if (args.Length == 2 && args[0] == "--verify-browser")
{
    Gbx<CGameItemModel> Download(string name) => Reopen(File.ReadAllBytes(Path.Combine(args[1], name + ".Item.Gbx")));
    var preserved = (NPlugItem_SVariantList)Download("browser-preserved").Node.EntityModel!;
    Check(preserved.Variants!.Length == 2 && preserved.Version == 1, "Browser selection export must retain the whole list");
    Check(preserved.Variants[0].HiddenInManualCycle && preserved.Variants[0].Tags.GetValueOrDefault("surface") == "road", "Browser export must retain first variant metadata after selecting second");
    Check(Download("browser-second").Node.EntityModel is CPlugStaticObjectModel, "Selected-file export must not implicitly combine");
    var combinedDownload = Download("browser-combined");
    var browserList = (NPlugItem_SVariantList)combinedDownload.Node.EntityModel!;
    Check(browserList.Variants!.Length == 3 && browserList.Variants[0].HiddenInManualCycle, "Browser explicit combine must retain all entries and flags");
    Check(combinedDownload.Node.Name == "Fixture", "Browser combine must use first file metadata even when second is selected");
    Check(Download("browser-single").Node.EntityModel is NPlugItem_SVariantList { Variants.Length: 1 }, "Browser one-entry export must retain variant wrapper");
}

// Merged composite export with group motion chains carrier and member constraints
CGameItemModel MakeKinematicItem(string name)
{
    var surface = new CPlugSurface
    {
        Surf = new CPlugSurface.Mesh
        {
            Version = 6,
            Vertices = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)],
            Triangles = [new(new Int3(0, 1, 2), 0, 0, 0)]
        }
    };
    surface.CreateChunk<CPlugSurface.Chunk0900C003>().Version = 2;
    var dyna = new CPlugDynaObjectModel
    {
        Version = 13,
        IsStatic = false,
        Mesh = new CPlugSolid2Model(),
        StaticShape = surface,
        DynaShape = surface
    };
    var constraint = new NPlugDyna_SKinematicConstraint
    {
        Version = 0,
        SubVersion = 3,
        TransAxis = NPlugDyna_SKinematicConstraint.EAxis.Y,
        TransMin = 0,
        TransMax = 1,
        TransAnimFunc = new() { IsDuration = true, SubFuncs = [new() { Ease = NPlugDyna_SKinematicConstraint.AnimEase.Linear, Duration = new(1000) }] },
        RotAnimFunc = new() { IsDuration = true, SubFuncs = [new() { Ease = NPlugDyna_SKinematicConstraint.AnimEase.Linear, Duration = new(1000) }] }
    };
    var prefab = new CPlugPrefab
    {
        Version = 11,
        Ents =
        [
            new()
            {
                Rotation = new Quat(0, 0, 0, 1),
                Model = dyna,
                Params = new NPlugDynaObjectModel_SInstanceParams
                {
                    Version = 2,
                    IsKinematic = true,
                    PeriodSc = 1,
                    PeriodScMax = -1,
                    Phase01 = -1,
                    Phase01Max = -1
                }
            },
            new()
            {
                Rotation = new Quat(0, 0, 0, 1),
                Model = constraint,
                Params = new NPlugDyna_SPrefabConstraintParams
                {
                    Version = 0,
                    Ent1 = -1,
                    Ent2 = 0,
                    Pos1 = default,
                    Pos2 = default
                }
            }
        ]
    };
    var item = new CGameItemModel
    {
        Ident = new Ident(name, 26, "FixtureGenerator"),
        Name = name,
        ItemType = CGameItemModel.EItemType.Ornament,
        EntityModel = prefab
    };
    item.CreateChunk<CGameItemModel.HeaderChunk2E002000>();
    item.CreateChunk<CGameItemModel.Chunk2E002019>().Version = 15;
    item.CreateChunk<CGameCtnCollector.Chunk2E00100C>();
    return item;
}

var kItem1 = MakeKinematicItem("Kin1");
var kDoc1 = new Gbx<CGameItemModel>(kItem1);
var kSource1 = ItemVariantSource.FromFile("kin1", kDoc1)[0];

var kItem2 = MakeKinematicItem("Kin2");
var kDoc2 = new Gbx<CGameItemModel>(kItem2);
var kSource2 = ItemVariantSource.FromFile("kin2", kDoc2)[0];

var groupMotion = new ItemVariantSource.GroupKinematicMotion(
    NPlugDyna_SKinematicConstraint.EAxis.Y, 0, 5,
    new ItemVariantSource.GroupAnimKey[]
    {
        new(NPlugDyna_SKinematicConstraint.AnimEase.Linear, false, 1000),
        new(NPlugDyna_SKinematicConstraint.AnimEase.Linear, true, 1000)
    },
    NPlugDyna_SKinematicConstraint.EAxis.Y, 0, 90,
    new ItemVariantSource.GroupAnimKey[]
    {
        new(NPlugDyna_SKinematicConstraint.AnimEase.Constant, false, 1000),
        new(NPlugDyna_SKinematicConstraint.AnimEase.QuadInOut, false, 1000)
    });
var groupDef = new ItemVariantSource.GroupMergeDefinition(
    1,
    [0, 1],
    new ItemVariantSource.MergeRootTransform(new Vec3(0, 0, 0), new Quat(0, 0, 0, 1)),
    groupMotion);

using var mergedMs = new MemoryStream();
ItemVariantSource.SaveMergedPrefab([kSource1, kSource2], mergedMs, null, [groupDef]);
var mergedBytes = mergedMs.ToArray();
var reloadedGbx = Gbx.Parse<CGameItemModel>(new MemoryStream(mergedBytes));
var mergedScene = ItemScene.Build(reloadedGbx.Node, 0);
Check(!mergedScene.Preview.Diagnostics.Any(d => d.Code == "unmapped-visual"),
    "Merged export contains an unmapped visual; Trackmania may reject or crash while loading.");

var entries = mergedScene.Handles.Entries.ToDictionary(e => e.Path);
var rootP = mergedScene.Handles.Prefabs.FirstOrDefault(p => !p.Path.Contains("/ent:", StringComparison.Ordinal));
var (sl, _, _) = ItemMotionBindings.CollectSlots(rootP.Source, rootP.Path);
foreach (var entry in mergedScene.Handles.Entries)
{
    if (entry.Entry.Model is NPlugDyna_SKinematicConstraint kc)
    {
        var binding = ItemMotionBindings.Resolve(kc, sl, entry.Entry.Params as NPlugDyna_SPrefabConstraintParams, rootP.Path);
        var ch = binding.Child.Path is null ? null : entries.GetValueOrDefault(binding.Child.Path);
        var pr = binding.Parent.IsWorld
            ? System.Numerics.Matrix4x4.Identity
            : binding.Parent.Path is null ? null : entries.GetValueOrDefault(binding.Parent.Path)?.WorldTransform;
        Console.WriteLine($"ENTRY: {entry.Path}");
        Console.WriteLine($"  childPath: {binding.Child.Path}, found: {ch != null}, childRest: {ch?.WorldTransform}");
        Console.WriteLine($"  parentPath: {binding.Parent.Path}, isWorld: {binding.Parent.IsWorld}, found: {pr != null}, parentRest: {pr}");
        if (ch?.WorldTransform is System.Numerics.Matrix4x4 cr)
            Console.WriteLine($"  child rigid: {ItemMotionTransforms.IsRigid(cr)}");
        if (pr is System.Numerics.Matrix4x4 prVal)
            Console.WriteLine($"  parent rigid: {ItemMotionTransforms.IsRigid(prVal)}");
    }
}

var mergedPreview = AuthoredMotionPreview.Build(mergedScene);
Console.WriteLine($"Tracks: {mergedPreview.Tracks.Count}");
foreach (var diag in mergedPreview.Diagnostics) Console.WriteLine($"  DIAG: {diag}");
foreach (var tr in mergedPreview.Tracks) Console.WriteLine($"  TRACK: child={tr.ChildPath}, parent={tr.ParentPath ?? "<world>"}");
Check(mergedPreview.Diagnostics.Count == 0, $"Unexpected diagnostics: {string.Join("; ", mergedPreview.Diagnostics)}");
var rootTrack = mergedPreview.Tracks.FirstOrDefault(t => t.ParentPath is null && t.ChildPath.EndsWith("/ent:0/ent:0", StringComparison.Ordinal))
    ?? mergedPreview.Tracks.FirstOrDefault(t => t.ParentPath is null)
    ?? throw new Exception("Expected at least one world-root track.");
var childTracks = mergedPreview.Tracks.Where(t => t.ParentPath == rootTrack.ChildPath).ToArray();
Check(mergedPreview.Tracks.Count >= 3, $"Expected at least 3 tracks, got {mergedPreview.Tracks.Count}");
Check(mergedPreview.Tracks.Count(t => t.ParentPath is null) >= 1, "Expected at least one world-root track.");
Check(mergedPreview.Tracks.Count(t => t.ParentPath == rootTrack.ChildPath) >= 2,
    "Expected at least two child tracks parented to the group carrier.");

Console.WriteLine($"PASS: {passed} variant preservation checks (parse/save/reparse and failed output).");

sealed class FailingStream : MemoryStream
{
    public override void Write(byte[] buffer, int offset, int count) => throw new IOException("Synthetic output failure");
    public override void Write(ReadOnlySpan<byte> buffer) => throw new IOException("Synthetic output failure");
    public override void WriteByte(byte value) => throw new IOException("Synthetic output failure");
}

sealed class ReferencedFixture : Gbx<CGameItemModel>
{
    public ReferencedFixture(CGameItemModel item, GbxRefTable references) : base(item) { RefTable = references; }
}

