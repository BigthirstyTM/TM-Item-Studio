using System.Numerics;
using System.Text.Json;
using GBX.NET;
using GBX.NET.Components;
using GBX.NET.Engines.GameData;
using GBX.NET.Engines.Meta;
using GBX.NET.Engines.MetaNotPersistent;
using GBX.NET.Engines.MwFoundations;
using GBX.NET.Engines.Plug;
using TM_Item_Studio.Models;

var failed = 0;
var passed = 0;
Check("document cache preserves shared occurrences, fresh paths and explicit edit invalidation", () =>
{
    var visual = Visual();
    var solid = new CPlugSolid2Model { Visuals = new[] { visual } };
    var first = new CPlugPrefab { Ents = new[] { Ent(new CPlugStaticObjectModel { Mesh = solid }, new Vec3(10, 0, 0)) } };
    var second = new CPlugPrefab { Ents = new[] { Ent(new CPlugStaticObjectModel { Mesh = solid }, new Vec3(20, 0, 0)) } };
    var cache = new ItemSceneGeometryCache();
    var a = ItemScene.Build(first, 0, 0, cache).Preview.Geometry.Single();
    var b = ItemScene.Build(second, 0, 1, cache).Preview.Geometry.Single();
    var again = ItemScene.Build(first, 0, 2, cache).Preview.Geometry.Single();
    Near(a.Positions.Take(3), 11, 0, 0); Near(b.Positions.Take(3), 21, 0, 0);
    Require(a.GeometryId.HasValue && a.GeometryId == b.GeometryId, "Shared parsed visual identity lost across variants.");
    Require(ReferenceEquals(a.LocalPositions, b.LocalPositions) && ReferenceEquals(a.Positions, again.Positions), "Geometry was rebuilt.");
    Require(again.Path.Contains("variant:2") && again.EntityPath!.Contains("variant:2"), "Cache retained stale occurrence paths.");
    var unrelated = ItemScene.Build(Visual(), 1, null, cache).Preview.Geometry.Single();
    Require(unrelated.GeometryId != a.GeometryId, "Snapshot source ID aliased an unrelated visual.");
    visual.VertexStreams[0].Positions![0] = new Vec3(5, 0, 0);
    var epoch = cache.Epoch;
    cache.Clear();
    var edited = ItemScene.Build(second, 0, 1, cache).Preview.Geometry.Single();
    Near(edited.Positions.Take(3), 25, 0, 0); Near(a.Positions.Take(3), 11, 0, 0);
    Require(cache.Epoch != epoch && !ReferenceEquals(edited.LocalPositions, a.LocalPositions), "In-place edit did not invalidate buffers.");
});
Check("nested rotations, repeated prefab and original entry ownership", () =>
{
    var solid = Solid();
    var nested = new CPlugPrefab { Ents = new[] {
        Ent(new CPlugStaticObjectModel { Mesh = Solid() }, new Vec3(0, 5, 0)),
        Ent(new CPlugDynaObjectModel { Mesh = solid }, new Vec3(2, 0, 0), Z90()),
        Ent(new CPlugDynaObjectModel { Mesh = solid }, new Vec3(0, 3, 0)),
        Ent(new NPlugDyna_SKinematicConstraint()) } };
    var root = new CPlugPrefab { Ents = new[] {
        Ent(nested, new Vec3(10, 0, 0), Z90()), Ent(nested, new Vec3(20, 0, 0), Z90()) } };
    var result = ItemScene.Build(root, 7, 2);
    var scene = result.Preview;
    Require(scene.Geometry.Count == 6, "Every shared occurrence must render.");
    var a = scene.Geometry.Single(x => x.EntityPath == "doc:7/variant:2/root/ent:0/ent:1");
    var b = scene.Geometry.Single(x => x.EntityPath == "doc:7/variant:2/root/ent:1/ent:1");
    Near(a.Positions.Take(3), 9, 2, 0);
    Near(b.Positions.Take(3), 19, 2, 0);
    Near(a.Normals!.Take(3), -1, 0, 0);
    Require(a.SourceId == b.SourceId && a.Path != b.Path, "Shared identity must differ from occurrence path.");
    Require(result.Handles.Prefabs.Count == 3, "Repeated nested prefab lost.");
    var owners = result.Handles.Entries.Where(x => ReferenceEquals(x.Prefab, nested)).ToArray();
    Require(owners.Length == 8 && owners.Select(x => x.OriginalIndex).SnapshotEquals(new[] { 0, 1, 2, 3, 0, 1, 2, 3 }), "Original array slots changed.");
    Require(owners[3].Entry.Model is NPlugDyna_SKinematicConstraint, "Constraint handle missing.");
    Require(scene.Nodes.Count(x => x.Kind == ItemSceneKind.Constraint) == 2, "Constraint occurrences collapsed.");
    Require(ReferenceEquals(result.Handles.Prefabs[1].Source, result.Handles.Prefabs[2].Source), "Source graph cloned.");
    Require(!scene.Diagnostics.Any(x => x.State == ItemSceneState.Invalid), "Valid fixture rejected.");
});

Check("path-local cycles retain independent instances and serializable preview", () =>
{
    var nested = new CPlugPrefab();
    nested.Ents = new[] { Ent(nested), Ent(new CPlugStaticObjectModel { Mesh = Solid() }) };
    var result = ItemScene.Build(new CPlugPrefab { Ents = new[] { Ent(nested), Ent(nested) } }, 0);
    Require(result.Preview.Geometry.Count == 2, "Cycle guard must not globally deduplicate.");
    Require(result.Preview.Nodes.Count(x => x.State == ItemSceneState.Cycle) == 2, "Missing cycle diagnostics.");
    var json = JsonSerializer.Serialize(result.Preview);
    Require(json.Contains("Positions") && !json.Contains("Ents"), "Preview leaks GBX graph.");
});

Check("save/reparse keeps shared prefab topology and entry transforms", () =>
{
    var nested = new CPlugPrefab { Ents = new[] {
        Ent(new CPlugStaticObjectModel(), new Vec3(0, 5, 0)),
        Ent(new CPlugDynaObjectModel(), new Vec3(2, 0, 0), Z90()),
        Ent(new CPlugDynaObjectModel(), new Vec3(0, 3, 0)) } };
    var item = new CGameItemModel { EntityModel = new CPlugPrefab { Ents = new[] {
        Ent(nested, new Vec3(10, 0, 0), Z90()), Ent(nested, new Vec3(20, 0, 0), Z90()) } },
        ItemType = CGameItemModel.EItemType.Ornament };
    item.CreateChunk<CGameItemModel.HeaderChunk2E002000>();
    item.CreateChunk<CGameItemModel.Chunk2E002019>().Version = 15;
    var file = new Gbx<CGameItemModel>(item) { BodyCompression = GbxCompression.Uncompressed };
    using var before = new MemoryStream(); file.Save(before);
    ItemScene.Build(item, 0);
    using var after = new MemoryStream(); file.Save(after);
    Require(before.ToArray().SnapshotEquals(after.ToArray()), "Traversal changed serialized source bytes.");
    after.Position = 0;
    var reopened = Gbx.Parse<CGameItemModel>(after);
    var root = (CPlugPrefab)reopened.Node.EntityModel!;
    Require(ReferenceEquals(root.Ents[0].Model, root.Ents[1].Model), "Reopened instances lost shared topology.");
    var result = ItemScene.Build(reopened.Node, 0);
    Require(result.Handles.Prefabs.Count == 3 && result.Handles.Entries.Count == 8, "Reopened inventory differs.");
    var child = result.Handles.Entries.Single(x => x.Path.EndsWith("/ent:0/ent:1"));
    var p = Vector3.Transform(Vector3.UnitX, child.WorldTransform!.Value);
    Near(new[] { p.X, p.Y, p.Z }, 9, 2, 0);
});

Check("attribute streams join by semantic, retaining UV0 and UV1", () =>
{
    var visual = Visual();
    var positions = visual.VertexStreams[0];
    positions.UVs.Clear();
    var attributes = new CPlugVertexStream { UVs = new() {
        [0] = new[] { new Vec2(.1f, .2f), new Vec2(.3f, .4f), new Vec2(.5f, .6f) },
        [1] = new[] { new Vec2(.7f, .8f), new Vec2(.9f, 1), new Vec2(1.1f, 1.2f) } } };
    visual.VertexStreams.Add(attributes);
    var result = ItemScene.Build(visual, 0);
    var mesh = result.Preview.Geometry.Single();
    Require(mesh.Positions.Length == 9 && mesh.Normals!.Length == 9, "Separate attributes concatenated as vertices.");
    Near(mesh.UVs[0].Take(2), .1f, .2f);
    Near(mesh.UVs[1].Take(2), .7f, .8f);
    mesh.Positions[0] = 99;
    mesh.UVs[1][0] = 99;
    Require(positions.Positions![0].X == 1 && attributes.UVs[1][0].X == .7f, "Snapshot mutates authored arrays.");
    Require(result.Handles.Streams.Count == 2, "Source stream ownership missing.");
});

Check("duplicate position streams and mixed CPU data are unsupported", () =>
{
    var visual = Visual();
    visual.VertexStreams.Add(Visual().VertexStreams[0]);
    var result = ItemScene.Build(visual, 0).Preview;
    Require(result.Geometry.Count == 0 && Has(result, "ambiguous-attributes"), "Ambiguous position buffers accepted.");
    visual.VertexStreams.RemoveAt(1);
    visual.Vertices = new[] { Vertex(new Vec3(1, 0, 0)) };
    Require(Has(ItemScene.Build(visual, 0).Preview, "ambiguous-attributes"), "Mixed CPU and stream data accepted.");
    visual.Vertices = Array.Empty<CPlugVisual3D.Vertex>();
    visual.VertexStreams.Clear();
    visual.VertexStreams.Add(new CPlugVertexStream());
    Require(Has(ItemScene.Build(visual, 0).Preview, "opaque-stream"), "Opaque stream reported as absent.");
});

Check("CPU indexed attributes retain normals and multiple UV sets", () =>
{
    var visual = new CPlugVisualIndexedTriangles {
        Vertices = new[] { Vertex(new Vec3(1, 0, 0)), Vertex(new Vec3(0, 1, 0)), Vertex(new Vec3(0, 0, 0)) },
        IndexBuffer = new CPlugIndexBuffer { Indices = new[] { 0, 1, 2 } },
        TexCoords = new[] { TexCoords(.1f), TexCoords(.6f) } };
    var mesh = ItemScene.Build(visual, 0).Preview.Geometry.Single();
    Near(mesh.Normals!.Take(3), 1, 0, 0);
    Near(mesh.UVs[0].Take(2), .1f, 0);
    Near(mesh.UVs[1].Take(2), .6f, 0);
});

Check("material/visual/LOD mappings preserve original order and mask", () =>
{
    var solid = Solid();
    solid.Visuals = new CPlugVisual[] { Visual(), Visual() };
    solid.CustomMaterials = new[] { new CPlugSolid2Model.Material { MaterialName = "first" }, new CPlugSolid2Model.Material { MaterialName = "second" } };
    solid.ShadedGeoms = new[] {
        new CPlugSolid2Model.ShadedGeom { VisualIndex = 1, MaterialIndex = 0, LodMask = 6 },
        new CPlugSolid2Model.ShadedGeom { VisualIndex = 0, MaterialIndex = 1, LodMask = 1 },
        new CPlugSolid2Model.ShadedGeom { VisualIndex = 1, MaterialIndex = 1, LodMask = 8 } };
    var result = ItemScene.Build(solid, 0).Preview;
    Require(result.Geometry.Count == 2 && result.Mappings.Count == 3, "Mappings incorrectly duplicate geometry.");
    Require(result.Mappings[0].VisualIndex == 1 && result.Mappings[0].MaterialIndex == 0 && result.Mappings[0].LodMask == 6, "Shaded mapping guessed from visual order.");
    solid.ShadedGeoms[0].MaterialIndex = 5;
    Require(Has(ItemScene.Build(solid, 0).Preview, "mapping-index"), "Invalid material index accepted.");
    solid.ShadedGeoms[0].VisualIndex = -1;
    Require(ItemScene.Build(solid, 0).Preview.Mappings[0].State == ItemSceneState.Invalid, "Invalid visual index accepted.");
});

Check("bad indices and nonfinite attributes produce diagnostics without mutation", () =>
{
    foreach (var indices in new[] { new[] { 0, 1, 99 }, new[] { -1, 1, 2 }, new[] { 0, 1 } })
    {
        var visual = Visual();
        visual.IndexBuffer!.Indices = indices;
        var result = ItemScene.Build(visual, 0).Preview;
        Require(result.Geometry.Count == 0 && Has(result, "invalid-indices"), "Bad indices accepted.");
        Require(ReferenceEquals(visual.IndexBuffer.Indices, indices), "Input replaced.");
    }
    var invalid = Visual();
    invalid.VertexStreams[0].Positions![0] = new Vec3(float.NaN, 0, 0);
    Require(Has(ItemScene.Build(invalid, 0).Preview, "nonfinite-position"), "NaN accepted.");
    invalid = Visual();
    invalid.VertexStreams[0].Normals![0] = new Vec3(0, 0, 0);
    invalid.VertexStreams[0].UVs[0][0] = new Vec2(float.PositiveInfinity, 0);
    var channels = ItemScene.Build(invalid, 0).Preview;
    Require(channels.Geometry.Single().Normals is null && !channels.Geometry.Single().UVs.ContainsKey(0), "Invalid channels leaked.");
    Require(Has(channels, "invalid-normals") && Has(channels, "invalid-uv"), "Missing channel diagnostics.");
    JsonSerializer.Serialize(channels);
});

Check("invalid quaternions and overflow suppress geometry", () =>
{
    foreach (var q in new[] { new Quat(), new Quat(float.NaN, 0, 0, 1), new Quat(0, 0, 0, 2) })
    {
        var root = new CPlugPrefab { Ents = new[] { Ent(Solid(), default, q) } };
        var result = ItemScene.Build(root, 0).Preview;
        Require(result.Geometry.Count == 0 && Has(result, "invalid-transform"), "Invalid rotation accepted.");
        JsonSerializer.Serialize(result);
    }
    var overflow = new CPlugPrefab { Ents = new[] { Ent(new CPlugPrefab { Ents = new[] { Ent(Solid(), new Vec3(float.MaxValue, 0, 0)) } }, new Vec3(float.MaxValue, 0, 0)) } };
    Require(ItemScene.Build(overflow, 0).Preview.Geometry.Count == 0, "Overflow transform accepted.");
});

Check("inverse-transpose normals and finite source bounds", () =>
{
    Require(ItemScene.TryTransformNormal(new Vector3(1, 1, 0), Matrix4x4.CreateScale(2, 1, 1), out var normal), "Valid affine normal rejected.");
    Near(new[] { normal.X, normal.Y, normal.Z }, 1 / MathF.Sqrt(5), 2 / MathF.Sqrt(5), 0);
    Require(!ItemScene.TryTransformNormal(Vector3.UnitX, Matrix4x4.CreateScale(0, 1, 1), out _), "Singular matrix accepted.");
    var visual = Visual();
    visual.BoundingBox = new BoxAligned(float.NaN, 0, 0, 1, 1, 1);
    var result = ItemScene.Build(visual, 0).Preview;
    Require(Has(result, "nonfinite-source-bounds"), "Invalid authored bounds ignored.");
    Near(result.Geometry.Single().BoundsMin, 0, 0, 0);
    Near(result.Geometry.Single().BoundsMax, 1, 1, 0);
});

Check("external entity, mesh, shapes, variants and materials never resolve", () =>
{
    var calls = 0;
    var table = new GbxRefTable();
    table.ExternalNodes["external.Gbx"] = () => { calls++; throw new Exception("Unexpected external resolution"); };
    var file = new GbxRefTableFile(table, 0, false, "external.Gbx");
    var staticModel = new CPlugStaticObjectModel(); staticModel.References.Mesh.Descriptor = file; staticModel.References.Shape.Descriptor = file;
    var dynamicModel = new CPlugDynaObjectModel(); dynamicModel.References.Mesh.Descriptor = file; dynamicModel.References.DynaShape.Descriptor = file; dynamicModel.References.StaticShape.Descriptor = file; dynamicModel.References.LocAnim.Descriptor = file;
    var externalEntity = Ent(null); externalEntity.References.Model.Descriptor = file;
    var root = new CPlugPrefab { Ents = new[] { externalEntity, Ent(staticModel), Ent(dynamicModel) } };
    var result = ItemScene.Build(root, 0).Preview;
    Require(result.Diagnostics.Count(x => x.Code == "external-reference") == 7, "External slots not inventoried.");
    Require(result.Collisions.Count(x => x.State == ItemSceneState.Unresolved) == 3, "Unresolved collision reported absent.");
    var solid = Solid(); solid.CustomMaterials = null; solid.Materials = new[] { new External<CPlugMaterial>(null, file) };
    Require(ItemScene.Build(solid, 0).Preview.Materials.Single().State == ItemSceneState.Unresolved, "Material reference not inventoried.");
    var externalVariant = new NPlugItem_SVariant(); externalVariant.References.EntityModel.Descriptor = file; ItemScene.Build(externalVariant, 0, 0);
    var externalItem = new CGameItemModel(); externalItem.References.VisModelCustom.Descriptor = file; externalItem.References.PhyModelCustom.Descriptor = file; externalItem.References.EntityModelEdition.Descriptor = file; ItemScene.Build(externalItem, 0);
    Require(calls == 0, "A resolving getter was invoked.");
    // Prove the fixture trap is live; only this explicit control is allowed to invoke the loader.
    try { _ = staticModel.Mesh; } catch (Exception) { }
    Require(calls == 1, "External resolver trap was not active.");

    var resolvedTable = new GbxRefTable();
    var resolvedRef = new GbxRefTableFile(resolvedTable, 0, false, "resolved-mesh.Gbx");
    var resolvedSolid = Solid();
    resolvedTable.ExternalNodes[resolvedRef.FilePath] = () => new Gbx<CPlugSolid2Model>(resolvedSolid);
    var resolvedModel = new CPlugStaticObjectModel(); resolvedModel.References.Mesh.Descriptor = resolvedRef;
    var resolvedScene = ItemScene.Build(resolvedModel, 0, null, null, resolveExternal: true).Preview;
    Require(resolvedScene.Geometry.Count == 1 && !Has(resolvedScene, "external-reference"), "Opt-in external mesh resolution did not render the dependency.");
});

Check("unsupported nodes stay visible in inventory", () =>
{
    var result = ItemScene.Build(new CPlugCrystal(), 0).Preview;
    Require(result.Nodes.Single().State == ItemSceneState.Unsupported && Has(result, "unsupported-node"), "Unsupported root silently absent.");
    var primitive = ItemScene.Build(new CPlugSurface { Surf = new CPlugSurface.Sphere { Size = 2 } }, 0).Preview;
    Require(primitive.Collisions.Single().State == ItemSceneState.Unsupported && primitive.Geometry.Count == 0, "Unsupported primitive fabricated triangles.");
});

Check("selected variant scopes are explicit and null roots are absent", () =>
{
    var item = new CGameItemModel { EntityModel = new NPlugItem_SVariantList {
        Variants = new[] { new NPlugItem_SVariant { EntityModel = Solid() }, new NPlugItem_SVariant { EntityModel = Solid(), HiddenInManualCycle = true } } } };
    Require(ItemScene.Build(item, 3, 1).Preview.Geometry.Single().Path.StartsWith("doc:3/variant:1/root/"), "Variant scope missing.");
    Require(Has(ItemScene.Build(item, 3).Preview, "variant-selection"), "Missing selection guessed.");
    Require(Has(ItemScene.Build(item, 3, 9).Preview, "variant-selection"), "Out of range selection guessed.");
    Require(ItemScene.Build(null, 0).Preview.Nodes.Single().State == ItemSceneState.Absent, "Null root unsupported instead of absent.");
});

Check("light zero values and explicit socket ownership", () =>
{
    var light = new CPlugLightUserModel { Color = new Vec3(0, .5f, 0), Intensity = 0, Distance = 0 };
    var direct = ItemScene.Build(new CPlugPrefab { Ents = new[] { Ent(light, new Vec3(1, 2, 3)) } }, 0);
    var dto = direct.Preview.Lights.Single();
    Require(dto.Intensity == 0 && dto.Distance == 0 && dto.Color[0] == 0, "Zero value replaced.");
    Near(dto.Position!, 1, 2, 3);
    Require(direct.Handles.Lights.Single().Entry!.OriginalIndex == 0, "Position owner missing.");
    var solid = Solid(); solid.LightUserModels = new[] { light };
    var instance = new CPlugSolid2Model.LightInst { ModelIndex = 0, SocketIndex = 7 };
    solid.LightInsts = new[] { instance };
    var owned = ItemScene.Build(solid, 0);
    Require(owned.Preview.Lights.Single().Position is null && owned.Preview.Lights.Single().SocketIndex == 7, "Socket position guessed.");
    Require(ReferenceEquals(owned.Handles.Lights.Single().Instance, instance), "Light instance owner missing.");
    instance.ModelIndex = 99;
    Require(Has(ItemScene.Build(solid, 0).Preview, "light-model-index"), "Invalid model index accepted.");
});

Check("light ownership classes and value persistence capability", () =>
{
    var light = new CPlugLightUserModel { Color = new Vec3(0, .5f, 0), Intensity = 2, Distance = 5 };
    light.CreateChunk<CPlugLightUserModel.Chunk090F9000>();
    var direct = ItemScene.Build(new CPlugPrefab { Ents = new[] { Ent(light, new Vec3(1, 2, 3)) } }, 0).Preview;
    var dto = direct.Lights.Single();
    Require(dto.Ownership == ItemSceneLightOwnership.PrefabEntry && dto.ValuesPersist, "Entry ownership or persistence misclassified.");
    Require(dto.EntityPath!.EndsWith("/ent:0"), "Entry owner path missing.");
    Near(dto.Position!, 1, 2, 3);
    var owner = direct.Diagnostics.Single(x => x.Code == "light-owner-entry");
    Require(owner.State == ItemSceneState.Present && owner.Message.Contains("/ent:0"), "Entry ownership diagnostic missing the entry path.");
    Require(!Has(direct, "light-socket-transform") && !Has(direct, "light-values-not-persisted"), "Entry light misreported as blocked.");

    var bare = ItemScene.Build(light, 0).Preview;
    Require(bare.Lights.Single().Ownership == ItemSceneLightOwnership.SceneTransform && Has(bare, "light-owner-scene")
        && !Has(bare, "light-owner-entry"), "Scene-transform ownership misclassified.");
    var invalidOwner = ItemScene.Build(new CPlugPrefab { Ents = new[] { Ent(light, default, new Quat(0, 0, 0, 2)) } }, 0).Preview;
    Require(invalidOwner.Lights.Single().Ownership == ItemSceneLightOwnership.PrefabEntry
        && invalidOwner.Lights.Single().State == ItemSceneState.Invalid && !Has(invalidOwner, "light-owner-entry"),
        "Invalid entry transform reported as an owned position.");

    var socketLight = new CPlugLightUserModel { Color = new Vec3(.2f, .4f, .6f), Intensity = 3, Distance = 8 };
    socketLight.CreateChunk<CPlugLightUserModel.Chunk090F9000>();
    var solid = Solid();
    solid.LightUserModels = new[] { socketLight, new CPlugLightUserModel { Color = new Vec3(1, 0, 0), Intensity = 5, Distance = 9 },
        new CPlugLightUserModel { Color = new Vec3(0, 0, 1), Intensity = 1, Distance = 2 } };
    solid.LightInsts = new[] { new CPlugSolid2Model.LightInst { ModelIndex = 0, SocketIndex = 7 },
        new CPlugSolid2Model.LightInst { ModelIndex = 1, SocketIndex = 3 } };
    var owned = ItemScene.Build(solid, 0).Preview;
    var instanced = owned.Lights.Single(x => x.SocketIndex == 7);
    Require(instanced.Ownership == ItemSceneLightOwnership.SolidInstance, "Instance ownership misclassified.");
    Require(instanced.Position is null && instanced.ModelIndex == 0, "Socket data not retained as typed ownership.");
    var blocked = owned.Diagnostics.Single(x => x.Code == "light-socket-transform" && x.Path.EndsWith("lightInst:0"));
    Require(blocked.Message.Contains("090BA000") && blocked.Message.Contains("not an array index into positions"), "Socket diagnostic does not state the exact blocker.");
    Require(owned.Lights.Count(x => x.Ownership == ItemSceneLightOwnership.SolidInstance) == 2
        && Has(owned, "uninstanced-light"), "Uninstanced model leaked into the editable inventory.");
    Require(owned.Diagnostics.Any(x => x.Code == "uninstanced-light" && x.Path.EndsWith("lightModel:2")), "Uninstanced light not reported at its slot.");

    var unpersisted = owned.Lights.Single(x => !x.ValuesPersist);
    Require(unpersisted.Path.EndsWith("lightInst:1") && unpersisted.SocketIndex == 3 && Has(owned, "light-values-not-persisted"), "Missing chunk not surfaced as capability info.");
    var legacy = Solid();
    legacy.Lights = new[] { new CPlugSolid2Model.Light() };
    var legacyScene = ItemScene.Build(legacy, 0).Preview;
    Require(legacyScene.Lights.Count == 0 && Has(legacyScene, "legacy-light"), "Legacy array must stay diagnostic-only.");
    Require(legacyScene.Nodes.Any(x => x.Kind == ItemSceneKind.Light && x.State == ItemSceneState.Unsupported), "Legacy light node missing.");
});

Check("light save/reparse keeps ownership, sockets and persisted values", () =>
{
    var persisted = new CPlugLightUserModel { Color = new Vec3(.2f, .4f, .6f), Intensity = 3, Distance = 8 };
    persisted.CreateChunk<CPlugLightUserModel.Chunk090F9000>().Version = 1;
    var volatileLight = new CPlugLightUserModel { Color = new Vec3(1, 0, 0), Intensity = 5, Distance = 9 };
    var solid = new CPlugSolid2Model { Visuals = Array.Empty<CPlugVisual>(), CustomMaterials = Array.Empty<CPlugSolid2Model.Material>(), ShadedGeoms = Array.Empty<CPlugSolid2Model.ShadedGeom>() };
    solid.CreateChunk<CPlugSolid2Model.Chunk090BB000>().Version = 34;
    solid.LightUserModels = new[] { persisted, volatileLight };
    solid.LightInsts = new[] { new CPlugSolid2Model.LightInst { ModelIndex = 0, SocketIndex = 7 },
        new CPlugSolid2Model.LightInst { ModelIndex = 1, SocketIndex = 3 } };
    var file = new Gbx<CPlugSolid2Model>(solid) { BodyCompression = GbxCompression.Uncompressed };
    using var before = new MemoryStream(); file.Save(before);
    ItemScene.Build(solid, 0);
    using var after = new MemoryStream(); file.Save(after);
    Require(before.ToArray().SnapshotEquals(after.ToArray()), "Traversal changed serialized source bytes.");
    after.Position = 0;
    var reopened = Gbx.Parse<CPlugSolid2Model>(after).Node;
    var result = ItemScene.Build(reopened, 0).Preview;
    var instanced = result.Lights.Single(x => x.SocketIndex == 7);
    Require(instanced.Ownership == ItemSceneLightOwnership.SolidInstance, "Instance ownership lost on reparse.");
    Require(instanced.SocketIndex == 7 && instanced.ModelIndex == 0, "Socket/model indices did not round-trip.");
    Require(instanced.ValuesPersist && instanced.Intensity == 3 && instanced.Distance == 8, "Persisted light levels lost.");
    Near(instanced.Color, .2f, .4f, .6f);
    var lost = result.Lights.Single(x => !x.ValuesPersist);
    Require(Has(result, "light-values-not-persisted") && !(lost.Color[0] == 1 && lost.Intensity == 5), "Values without chunk 090F9000 falsely persisted.");
    Require(!Has(result, "light-model-index"), "Valid instance rejected after reparse.");

    var item = new CGameItemModel { EntityModel = new CPlugPrefab { Ents = new[] { Ent(persisted, new Vec3(10, 0, 0)) } },
        ItemType = CGameItemModel.EItemType.Ornament };
    item.CreateChunk<CGameItemModel.HeaderChunk2E002000>();
    item.CreateChunk<CGameItemModel.Chunk2E002019>().Version = 15;
    var itemFile = new Gbx<CGameItemModel>(item) { BodyCompression = GbxCompression.Uncompressed };
    using var itemStream = new MemoryStream(); itemFile.Save(itemStream);
    itemStream.Position = 0;
    var reparsed = ItemScene.Build(Gbx.Parse<CGameItemModel>(itemStream).Node, 0).Preview;
    var entryLight = reparsed.Lights.Single();
    Require(entryLight.Ownership == ItemSceneLightOwnership.PrefabEntry, "Entry ownership lost on reparse.");
    Near(entryLight.Position!, 10, 0, 0);
    Require(Has(reparsed, "light-owner-entry") && entryLight.ValuesPersist, "Entry capability lost on reparse.");
});

Check("collision mesh, compound transform, cycle and generated status", () =>
{
    var mesh = new CPlugSurface.Mesh { Version = 6, Vertices = new[] { new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 0) },
        Triangles = new[] { new CPlugSurface.Mesh.Triangle(new Int3(0, 1, 2), 0, 0, 0) } };
    var compound = new CPlugSurface.Compound { Surfs = new CPlugSurface.ISurf[] { mesh },
        SurfLocs = new[] { new Iso4(0, -1, 0, 1, 0, 0, 0, 0, 1, 2, 0, 0) } };
    var result = ItemScene.Build(new CPlugSurface { Surf = compound }, 0).Preview;
    Near(result.Geometry.Single().Positions.Take(3), 2, 1, 0);
    Require(result.Geometry.Single().IsCollision, "Collision tagged visual.");
    compound.Surfs = new CPlugSurface.ISurf[] { compound };
    Require(Has(ItemScene.Build(new CPlugSurface { Surf = compound }, 0).Preview, "collision-cycle-or-limit"), "Collision cycle not handled.");
    var generated = ItemScene.Build(new CPlugStaticObjectModel { Mesh = Solid(), IsMeshCollidable = true }, 0).Preview;
    Require(generated.Collisions.Single().State == ItemSceneState.Unsupported && Has(generated, "generated-collision"), "Generated collision claimed absent or verified.");
});

Check("collision sources classify slots without resolving externals", () =>
{
    var mesh = ReopenSurface(new CPlugSurface.Mesh { Version = 6, Vertices = [new(1, 0, 0), new(0, 1, 0), Vec3.Zero],
        Triangles = [new(new(0, 1, 2), 0, 0, 0)] });
    var calls = 0;
    var table = new GbxRefTable();
    table.ExternalNodes["phy.Gbx"] = () => { calls++; throw new Exception("Unexpected phy resolution"); };
    var external = new GbxRefTableFile(table, 0, false, "phy.Gbx");

    var present = ItemScene.Build(new CPlugStaticObjectModel { Shape = mesh }, 0).Preview;
    Require(present.Collisions.Single(x => x.Source == ItemSceneCollisionSource.StaticObjectShape).State == ItemSceneState.Present, "Present static shape misclassified.");
    var absent = ItemScene.Build(new CPlugStaticObjectModel(), 0).Preview;
    Require(absent.Collisions.Single(x => x.Source == ItemSceneCollisionSource.StaticObjectShape).State == ItemSceneState.Absent, "Absent static shape misclassified.");
    var extModel = new CPlugStaticObjectModel(); extModel.References.Shape.Descriptor = external; var ext = ItemScene.Build(extModel, 0).Preview;
    Require(ext.Collisions.Single(x => x.Source == ItemSceneCollisionSource.StaticObjectShape).State == ItemSceneState.Unresolved && calls == 0, "External static shape misclassified or resolved.");
    var generated = ItemScene.Build(new CPlugStaticObjectModel { Mesh = Solid(), IsMeshCollidable = true }, 0).Preview;
    Require(generated.Collisions.Single(x => x.Source == ItemSceneCollisionSource.GeneratedMeshCollision).State == ItemSceneState.Unsupported
        && Has(generated, "generated-collision"), "Generated collision misclassified.");

    var trigger = ItemScene.Build(new CGameCommonItemEntityModel { TriggerShape = mesh }, 0).Preview;
    Require(trigger.Collisions.Single(x => x.Source == ItemSceneCollisionSource.CommonItemTrigger).State == ItemSceneState.Present
        && Has(trigger, "trigger-transform"), "Present trigger misclassified.");
    var noTrigger = ItemScene.Build(new CGameCommonItemEntityModel(), 0).Preview;
    Require(noTrigger.Collisions.Single(x => x.Source == ItemSceneCollisionSource.CommonItemTrigger).State == ItemSceneState.Absent, "Absent trigger misclassified.");
    var oddTrigger = ItemScene.Build(new CGameCommonItemEntityModel { TriggerShape = new CPlugCrystal() }, 0).Preview;
    Require(oddTrigger.Collisions.Single(x => x.Source == ItemSceneCollisionSource.CommonItemTrigger).State == ItemSceneState.Unsupported, "Non-surface trigger node misclassified.");

    var dyna = ItemScene.Build(new CPlugDynaObjectModel { DynaShape = mesh }, 0).Preview;
    Require(dyna.Collisions.Single(x => x.Source == ItemSceneCollisionSource.DynamicObjectShape).State == ItemSceneState.Present, "Dynamic shape misclassified.");
    Require(dyna.Collisions.Single(x => x.Source == ItemSceneCollisionSource.DynamicObjectStaticShape).State == ItemSceneState.Absent, "Dynamic static shape misclassified.");

    var phy = new CGameObjectPhyModel { HitShapeFid = mesh }; phy.References.MoveShapeFid.Descriptor = external;
    var phyScene = ItemScene.Build(phy, 0).Preview;
    Require(phyScene.Collisions.Single(x => x.Source == ItemSceneCollisionSource.GameObjectHitShape).State == ItemSceneState.Present, "Phy hit shape misclassified.");
    Require(phyScene.Collisions.Single(x => x.Source == ItemSceneCollisionSource.GameObjectMoveShape).State == ItemSceneState.Unresolved && calls == 0, "Phy move shape resolved or misclassified.");
    Require(phyScene.Diagnostics.Any(x => x.Code == "external-reference" && x.Path.EndsWith("/moveShapeFid")), "Phy external shape diagnostic missing.");
    Require(phyScene.Collisions.Single(x => x.Source == ItemSceneCollisionSource.GameObjectTriggerShape).State == ItemSceneState.Absent, "Phy trigger shape misclassified.");

    // Chunk 2E006001 v11+ serializes a shape name instead of a node ref; that slot is referenced, not absent.
    var namedPhy = new CGameObjectPhyModel { TriggerShape = "BakedTriggerShape" };
    var named = ItemScene.Build(namedPhy, 0).Preview;
    var namedRecord = named.Collisions.Single(x => x.Source == ItemSceneCollisionSource.GameObjectTriggerShape);
    Require(namedRecord.State == ItemSceneState.Unresolved && namedRecord.Representation.Contains("BakedTriggerShape")
        && named.Nodes.Single(x => x.Path.EndsWith("/triggerShapeFid")).State == ItemSceneState.Unresolved, "Named shape reference reported absent.");
    namedPhy.Triggers = new[] { new CPlugTriggerAction(), new CPlugTriggerAction() };
    var counted = ItemScene.Build(namedPhy, 0).Preview;
    Require(counted.Diagnostics.Any(x => x.Code == "phy-trigger-actions" && x.Message.Contains("2") && x.Path.EndsWith("/triggers")), "Trigger actions not counted.");

    var externalPhyItem = new CGameItemModel(); externalPhyItem.References.PhyModelCustom.Descriptor = external; var item = ItemScene.Build(externalPhyItem, 0).Preview;
    Require(item.Collisions.Single(x => x.Source == ItemSceneCollisionSource.ItemPhyModel).State == ItemSceneState.Unresolved && calls == 0, "Item phy model resolved or misclassified.");
    Require(ItemScene.Build(mesh, 0).Preview.Collisions.Single().Source == ItemSceneCollisionSource.SurfaceSlot, "Plain surface visit misclassified.");
});

Check("collision inventory is read-only over serialized item bytes", () =>
{
    var shapeMesh = ReopenSurface(new CPlugSurface.Mesh { Version = 6, Vertices = [new(1, 0, 0), new(0, 1, 0), Vec3.Zero],
        Triangles = [new(new(0, 1, 2), 0, 0, 0)] });
    var common = new CGameCommonItemEntityModel {
        StaticObject = new CPlugStaticObjectModel { Version = 3, Shape = shapeMesh },
        TriggerShape = ReopenSurface(new CPlugSurface.Mesh { Version = 6, Vertices = [new(2, 0, 0), new(0, 2, 0), Vec3.Zero],
            Triangles = [new(new(0, 1, 2), 0, 0, 0)] }) };
    common.CreateChunk<CGameCommonItemEntityModel.Chunk2E027000>().Version = 4;
    var item = new CGameItemModel { EntityModel = common, ItemType = CGameItemModel.EItemType.Ornament };
    item.CreateChunk<CGameItemModel.HeaderChunk2E002000>();
    item.CreateChunk<CGameItemModel.Chunk2E002019>().Version = 15;
    var file = new Gbx<CGameItemModel>(item) { BodyCompression = GbxCompression.Uncompressed };
    using var before = new MemoryStream(); file.Save(before);
    var beforeInventory = ItemScene.Build(item, 0).Preview;
    using var after = new MemoryStream(); file.Save(after);
    Require(before.ToArray().SnapshotEquals(after.ToArray()), "Traversal changed serialized source bytes.");
    after.Position = 0;
    var reopened = Gbx.Parse<CGameItemModel>(after).Node;
    var result = ItemScene.Build(reopened, 0).Preview;
    Require(beforeInventory.Collisions.SnapshotEquals(result.Collisions), "Collision classification changed after reparse.");
    var sources = result.Collisions.Select(c => (c.Source, c.State)).ToArray();
    Require(sources.Contains((ItemSceneCollisionSource.StaticObjectShape, ItemSceneState.Present)), "Static shape lost after reparse.");
    Require(sources.Contains((ItemSceneCollisionSource.CommonItemTrigger, ItemSceneState.Present)) && Has(result, "trigger-transform"), "Trigger lost after reparse.");
    Require(result.Geometry.Count(x => x.IsCollision) == 1, "Collision geometry count changed after reparse.");

    // The common entity model serializes PhyModel/VisModel only at body version 0, so the
    // phy-model layout is exercised on its own ancient-layout node and as a standalone file.
    var phy = new CGameObjectPhyModel { HitShapeFid = ReopenSurface(new CPlugSurface.Mesh { Version = 6,
        Vertices = [new(3, 0, 0), new(0, 3, 0), Vec3.Zero], Triangles = [new(new(0, 1, 2), 0, 0, 0)] }),
        Triggers = new[] { new CPlugTriggerAction(), new CPlugTriggerAction() } };
    phy.CreateChunk<CGameObjectPhyModel.Chunk2E006001>().Version = 0;
    var ancient = new CGameCommonItemEntityModel { PhyModel = phy };
    ancient.CreateChunk<CGameCommonItemEntityModel.Chunk2E027000>().Version = 0;
    var phyFile = new Gbx<CGameCommonItemEntityModel>(ancient) { BodyCompression = GbxCompression.Uncompressed };
    using var phyBefore = new MemoryStream(); phyFile.Save(phyBefore);
    var phyInventory = ItemScene.Build(ancient, 0).Preview;
    using var phyAfter = new MemoryStream(); phyFile.Save(phyAfter);
    Require(phyBefore.ToArray().SnapshotEquals(phyAfter.ToArray()), "Traversal changed serialized phy bytes.");
    phyAfter.Position = 0;
    var phyResult = ItemScene.Build(Gbx.Parse<CGameCommonItemEntityModel>(phyAfter).Node, 0).Preview;
    Require(phyInventory.Collisions.SnapshotEquals(phyResult.Collisions), "Phy collision classification changed after reparse.");
    Require(phyResult.Collisions.Single(x => x.Source == ItemSceneCollisionSource.GameObjectHitShape).State == ItemSceneState.Present, "Phy hit shape lost after reparse.");
    Require(phyResult.Collisions.Where(x => x.Source is ItemSceneCollisionSource.GameObjectMoveShape or ItemSceneCollisionSource.GameObjectTriggerShape)
        .All(x => x.State == ItemSceneState.Absent), "Absent phy shape slots changed after reparse.");
    Require(phyResult.Geometry.Count(x => x.IsCollision) == 1, "Phy collision geometry lost after reparse.");
    Require(phyResult.Diagnostics.Any(x => x.Code == "phy-trigger-actions" && x.Message.Contains("2")), "Phy trigger action count lost after reparse.");

    // Chunk 2E006001 v11+ serializes a shape name instead of a node ref; the reference must stay unresolved.
    var namedPhy = new CGameObjectPhyModel { TriggerShape = "BakedTriggerShape" };
    namedPhy.CreateChunk<CGameObjectPhyModel.Chunk2E006001>().Version = 12;
    var namedFile = new Gbx<CGameObjectPhyModel>(namedPhy) { BodyCompression = GbxCompression.Uncompressed };
    using var namedBefore = new MemoryStream(); namedFile.Save(namedBefore);
    ItemScene.Build(namedPhy, 0);
    using var namedAfter = new MemoryStream(); namedFile.Save(namedAfter);
    Require(namedBefore.ToArray().SnapshotEquals(namedAfter.ToArray()), "Traversal changed serialized named-shape bytes.");
    namedAfter.Position = 0;
    var namedResult = ItemScene.Build(Gbx.Parse<CGameObjectPhyModel>(namedAfter).Node, 0).Preview;
    var namedTrigger = namedResult.Collisions.Single(x => x.Source == ItemSceneCollisionSource.GameObjectTriggerShape);
    Require(namedTrigger.State == ItemSceneState.Unresolved && namedTrigger.Representation.Contains("BakedTriggerShape"), "Named trigger reference lost after reparse.");
});

Check("tree roots, solid wrappers and nested affine locations", () =>
{
    var visual = CpuVisual();
    var tree = new CPlugTree { Visual = visual, Location = Iso4.Identity with { TX = 10 } };
    Near(ItemScene.Build(tree, 0).Preview.Geometry.Single().Positions.Take(3), 11, 0, 0);
    Near(ItemScene.Build(new CPlugSolid { Tree = tree }, 0).Preview.Geometry.Single().Positions.Take(3), 11, 0, 0);
    var child = new CPlugTree { Visual = visual, Location = new Iso4(0, -1, 0, 1, 0, 0, 0, 0, 1, 2, 0, 0) };
    var parent = new CPlugTree { Children = [child], Location = new Iso4(0, -1, 0, 1, 0, 0, 0, 0, 1, 10, 0, 0) };
    var result = ItemScene.Build(new CPlugPrefab { Ents = [Ent(new CPlugSolid { Tree = parent }, new(20, 0, 0))] }, 0);
    var mesh = result.Preview.Geometry.Single();
    Near(mesh.Positions, 29, 2, 0, 30, 1, 0, 30, 2, 0);
    Near(mesh.Normals!.Take(3), -1, 0, 0);
    Require(mesh.Path.EndsWith("/tree/children:0/visual") && mesh.EntityPath!.EndsWith("/ent:0"), "Tree visual occurrence/entry ownership lost.");
    Require(ReferenceEquals(result.Handles.Visuals.Single().Source, visual), "Tree traversal cloned visual.");
    parent.Location = Iso4.Identity with { XX = 2, YY = 1 };
    child.Location = null;
    visual.Vertices = [new(new(1, 0, 0), new Vec3(1, 1, 0), null, null, null, null, null), Vertex(new(0, 1, 0)), Vertex(Vec3.Zero)];
    Near(ItemScene.Build(parent, 0).Preview.Geometry.Single().Normals!.Take(3), 1 / MathF.Sqrt(5), 2 / MathF.Sqrt(5), 0);
    parent.Location = Iso4.Zero;
    var invalid = ItemScene.Build(parent, 0).Preview;
    Require(invalid.Geometry.Count == 0 && Has(invalid, "invalid-tree-transform"), "Singular tree location accepted.");
});

Check("shared trees, cycles and unsupported subclasses preserve base graph", () =>
{
    var shared = new CPlugTree { Visual = CpuVisual() };
    var root = new CPlugTree { Children = [shared, shared] };
    shared.Children.Add((CPlugTree)root);
    var result = ItemScene.Build(root, 0).Preview;
    Require(result.Geometry.Count == 2 && result.Nodes.Count(n => n.State == ItemSceneState.Cycle) == 2, "Tree traversal globally deduplicated or recursed through cycle.");
    Require(result.Geometry[0].SourceId == result.Geometry[1].SourceId && result.Geometry[0].Path != result.Geometry[1].Path, "Repeated tree occurrence identity lost.");
    var subclassNode = new CPlugTreeVisualMip { Visual = CpuVisual() }; subclassNode.Children.Add((CPlugTree)new CPlugTree { Visual = CpuVisual() }); var subclass = ItemScene.Build(subclassNode, 0).Preview;
    Require(subclass.Geometry.Count == 2 && Has(subclass, "tree-subclass"), "Unsupported subclass lost supported base visual/children.");
});

Check("tree external slots never resolve", () =>
{
    var calls = 0;
    var table = new GbxRefTable();
    table.ExternalNodes["external-tree.Gbx"] = () => { calls++; throw new Exception("Unexpected tree resolution"); };
    var file = new GbxRefTableFile(table, 0, false, "external-tree.Gbx");
    var solid = new CPlugSolid { Tree = new CPlugTree { Visual = CpuVisual() } }; solid.References.Tree.Descriptor = file;
    var result = ItemScene.Build(solid, 0).Preview;
    Require(result.Geometry.Count == 0 && result.Nodes.Single(n => n.Path.EndsWith("/tree")).State == ItemSceneState.Unresolved, "External TreeFile was followed or lost.");
    var externalTree = new CPlugTree { Visual = CpuVisual() }; externalTree.References.Shader.Descriptor = file; externalTree.References.FuncTree.Descriptor = file; var treeResult = ItemScene.Build(externalTree, 0).Preview;
    Require(treeResult.Geometry.Count == 1 && treeResult.Diagnostics.Count(d => d.Code == "external-reference") == 2 && calls == 0, "Tree resolving getter invoked.");
    try { var trapSolid = new CPlugSolid(); trapSolid.References.Tree.Descriptor = file; _ = trapSolid.Tree; } catch (Exception) { }
    Require(calls == 1, "External tree trap was not active.");
});

Check("collision versions select serialized cooked or ordinary triangles", () =>
{
    foreach (var version in new[] { 1, 2, 3, 5, 6, 7 })
    {
        var mesh = new CPlugSurface.Mesh { Version = version, Vertices = [new(1, 0, 0), new(0, 1, 0), Vec3.Zero] };
        if (version <= 5) mesh.CookedTriangles = [new(default, new(0, 1, 2), 0, 0, 0)];
        else mesh.Triangles = [new(new(0, 1, 2), 0, 0, 0)];
        var parsed = ReopenSurface(mesh);
        var result = ItemScene.Build(parsed, 0).Preview;
        Require(result.Collisions.Single().State == ItemSceneState.Present, $"Supported mesh version {version} rejected.");
        Near(result.Geometry.Single().Positions, 1, 0, 0, 0, 1, 0, 0, 0, 0);
        Require(result.Geometry.Single().Indices.SnapshotEquals(new[] { 0, 1, 2 }), "Wrong triangle layout decoded.");
    }
});

Check("collision unknown, ambiguous, missing and invalid layouts are distinguished", () =>
{
    foreach (var version in new[] { 0, 4, 99 })
    {
        var mesh = new CPlugSurface.Mesh { Version = version };
        var result = ItemScene.Build(ReopenSurface(mesh), 0).Preview;
        Require(result.Collisions.Single().State == ItemSceneState.Unsupported && Has(result, "collision-mesh-version"), "Undecoded collision version reported absent.");
        mesh.Vertices = [new(1, 0, 0), new(0, 1, 0), Vec3.Zero]; mesh.Triangles = [new(new(0, 1, 2), 0, 0, 0)];
        result = ItemScene.Build(new CPlugSurface { Surf = mesh }, 0).Preview;
        Require(result.Geometry.Count == 0 && result.Collisions.Single().State == ItemSceneState.Unsupported, "Unknown version arrays accepted.");
    }
    foreach (var version in new[] { 5, 6 })
    {
        var mesh = new CPlugSurface.Mesh { Version = version, Vertices = [new(1, 0, 0), new(0, 1, 0), Vec3.Zero],
            Triangles = [new(new(0, 1, 2), 0, 0, 0)], CookedTriangles = [new(default, new(0, 1, 2), 0, 0, 0)] };
        var result = ItemScene.Build(new CPlugSurface { Surf = mesh }, 0).Preview;
        Require(result.Geometry.Count == 0 && result.Collisions.Single().State == ItemSceneState.Invalid && Has(result, "collision-mesh-layout"), "Ambiguous layout accepted.");
        if (version == 5) mesh.CookedTriangles = null; else mesh.Triangles = null;
        result = ItemScene.Build(new CPlugSurface { Surf = mesh }, 0).Preview;
        Require(result.Geometry.Count == 0 && result.Collisions.Single().State == ItemSceneState.Invalid, "Wrong alternate array substituted.");
    }
    Require(ItemScene.Build(new CPlugSurface { Surf = new CPlugSurface.Mesh { Version = 6 } }, 0).Preview.Collisions.Single().State == ItemSceneState.Invalid, "Missing supported array not distinguished.");
    Require(ItemScene.Build(ReopenSurface(new CPlugSurface.Mesh { Version = 6, Triangles = [] }), 0).Preview.Collisions.Single().State == ItemSceneState.Absent, "Supported empty mesh should be absent.");
    var invalidMesh = new CPlugSurface.Mesh { Version = 6, Vertices = [Vec3.Zero], Triangles = [new(new(0, 1, 2), 0, 0, 0)] };
    var invalid = ItemScene.Build(new CPlugSurface { Surf = invalidMesh }, 0).Preview;
    Require(invalid.Geometry.Count == 0 && invalid.Collisions.Single().State == ItemSceneState.Invalid && Has(invalid, "invalid-indices"), "Invalid triangles labelled supported.");
    invalidMesh.Triangles = []; invalidMesh.Vertices = [new(float.NaN, 0, 0)];
    invalid = ItemScene.Build(new CPlugSurface { Surf = invalidMesh }, 0).Preview;
    Require(invalid.Collisions.Single().State == ItemSceneState.Invalid && Has(invalid, "nonfinite-position"), "Invalid empty mesh labelled absent.");
});

Check("skin MaterialIds retain authored shaded geometry slots", () =>
{
    var solid = Solid();
    solid.CustomMaterials = [];
    solid.MaterialIds = ["_SkinDmg_Skin"];
    var scene = ItemScene.Build(solid, 0).Preview;
    Require(scene.Geometry.Count == 1, "Skin geometry was lost.");
    Require(scene.Materials.Count == 1 && scene.Materials[0].Representation == "SkinMaterial", "Skin material table was not used.");
    Require(scene.Materials[0].GameMaterialName == "_SkinDmg_Skin", "Skin material identity was lost.");
    Require(!Has(scene, "mapping-index"), "Valid skin mapping was rejected.");
});

Check("Mesh Modeler edition crystals produce preview geometry", () =>
{
    var material = new CPlugCrystal.Material { MaterialName = "crystal-material" };
    var crystal = new CPlugCrystal
    {
        Materials = [material],
        Layers = [new CPlugCrystal.GeometryLayer
        {
            IsEnabled = true,
            IsVisible = true,
            Crystal = new CPlugCrystal.Crystal
            {
                Positions = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0), new(2, 0, 0), new(3, 0, 0), new(3, 1, 0), new(2, 1, 0)],
                Faces = [new CPlugCrystal.Face(
                    [new CPlugCrystal.Vertex(0, new Vec2(0, 0), new Vec2(0, 0)),
                     new CPlugCrystal.Vertex(1, new Vec2(1, 0), new Vec2(1, 0)),
                     new CPlugCrystal.Vertex(2, new Vec2(0, 1), new Vec2(0, 1))],
                    new CPlugCrystal.Part(), material, null),
                    new CPlugCrystal.Face(
                    [new CPlugCrystal.Vertex(3, new Vec2(0, 0), new Vec2(0, 0)),
                     new CPlugCrystal.Vertex(4, new Vec2(1, 0), new Vec2(1, 0)),
                     new CPlugCrystal.Vertex(5, new Vec2(1, 1), new Vec2(1, 1)),
                     new CPlugCrystal.Vertex(6, new Vec2(0, 1), new Vec2(0, 1))],
                    new CPlugCrystal.Part(), material, null)]
            }
        }]
    };
    var item = new CGameItemModel
    {
        EntityModelEdition = new CGameCommonItemEntityModelEdition { MeshCrystal = crystal }
    };
    var result = ItemScene.Build(item, 0).Preview;
    Require(result.Geometry.Count == 1, "Inline edition crystal did not produce geometry.");
    Require(result.Geometry[0].Indices.SnapshotEquals(new[] { 0, 1, 2, 3, 4, 5, 3, 5, 6 }) && result.Geometry[0].UVs.ContainsKey(0),
        "Crystal polygon triangulation or UV data was not converted.");
    Require(result.Materials.Single().Representation == "CrystalMaterial" && result.Mappings.Single().VisualIndex == 0,
        "Crystal material mapping was not exposed.");
    Require(!result.Diagnostics.Any(d => d.Code == "edition-model"), "Edition preview remained unsupported.");
    var before = result.Geometry[0];
    var deformation = new CPlugCrystal.DeformationLayer { IsEnabled = true,
        Transforms = [new Iso4(1, 0, 0, 0, 1, 0, 0, 0, 1, 500, 200, -400)] };
    crystal.Layers.Insert(0, deformation);
    var withModifier = ItemScene.Build(item, 0).Preview;
    Require(withModifier.Diagnostics.Any(d => d.Code == "edition-deformation"), "Unverified deformation must be explicit.");
    Require(withModifier.Geometry[0].WorldTransform!.SnapshotEquals(before.WorldTransform!), "Modifier incorrectly transformed the next layer.");
    deformation.IsEnabled = false;
    Require(!ItemScene.Build(item, 0).Preview.Diagnostics.Any(d => d.Code == "edition-deformation"), "Disabled deformation must not affect preview.");

});

Check("concave crystal polygons retain area and winding on all projection axes", () =>
{
    Vec3[] outline = [new(0, 0, 0), new(3, 0, 0), new(3, 3, 0), new(2, 3, 0),
        new(2, 1, 0), new(1, 1, 0), new(1, 3, 0), new(0, 3, 0)];
    foreach (var reverse in new[] { false, true })
    foreach (var axis in new[] { 0, 1, 2 })
    foreach (var scale in new[] { .001f, 1f, 10000f })
    {
        var original = reverse ? outline.Reverse().ToArray() : outline;
        var points = original.Select(p => axis == 0 ? new Vec3(0, p.X * scale, p.Y * scale)
            : axis == 1 ? new Vec3(p.Y * scale, 0, p.X * scale) : new Vec3(p.X * scale, p.Y * scale, 0)).ToArray();
        Require(CrystalPolygon.TryTriangulate(points, out var indices) && indices.Length == 18, "Concave face was not fully triangulated.");
        float totalArea = 0;
        for (var i = 0; i < indices.Length; i += 3)
        {
            var a = original[indices[i]]; var b = original[indices[i + 1]]; var c = original[indices[i + 2]];
            var area = ((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) / 2;
            Require(reverse ? area < 0 : area > 0, "Triangle winding changed.");
            totalArea += Math.Abs(area);
            var x = (a.X + b.X + c.X) / 3; var y = (a.Y + b.Y + c.Y) / 3;
            Require(!(x > 1 && x < 2 && y > 1), "Triangle fills the polygon notch.");
        }
        Require(Math.Abs(totalArea - 7) < .0001f, "Triangles overlap or lose polygon area.");
    }
});

Check("invalid crystal polygons are refused without partial triangle output", () =>
{
    Vec3[][] invalid = [
        [new(0, 0, 0), new(2, 2, 0), new(0, 2, 0), new(2, 0, 0)],
        [new(0, 0, 0), new(1, 0, 0), new(2, 0, 0)],
        [new(0, 0, 0), new(1, 0, 0), new(1, 0, 0), new(0, 1, 0)],
        [new(float.NaN, 0, 0), new(1, 0, 0), new(0, 1, 0)]];
    foreach (var points in invalid)
        Require(!CrystalPolygon.TryTriangulate(points, out var indices) && indices.Length == 0, "Malformed polygon produced triangles.");
});

Check("crystal face-corner UV seams and duplicate faces survive preview conversion", () =>
{
    var material = new CPlugCrystal.Material { MaterialName = "seams" };
    var part = new CPlugCrystal.Part();
    CPlugCrystal.Face Face(float u) => new([new(0, new Vec2(u, 0), default),
        new(1, new Vec2(u, 1), default), new(2, new Vec2(u + 1, 0), default)], part, material, null);
    var crystal = new CPlugCrystal.Crystal { Positions = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)],
        Groups = [part], Faces = [Face(0), Face(2)] };
    var item = new CGameItemModel { EntityModelEdition = new CGameCommonItemEntityModelEdition {
        MeshCrystal = new CPlugCrystal { Layers = [new CPlugCrystal.GeometryLayer {
            IsEnabled = true, IsVisible = true, Crystal = crystal }] } } };
    var mesh = ItemScene.Build(item, 0).Preview.Geometry.Single();
    Require(mesh.Indices.Length == 6, "Duplicate face was dropped.");
    Require(mesh.UVs[0][0] == 0 && mesh.UVs[0][6] == 2, "Shared position erased the face-corner UV seam.");
    Require(crystal.Positions.Length == 3 && crystal.Faces[1].Vertices[0].TexCoord.X == 2, "Preview mutated source corners.");
});

Check("planar deformation matches native Trackmania collision vertices", () =>
{
    var layer = NativeBend();
    Require(CrystalDeformation.TryCreate(layer, out var bend), "Native-measured bend rejected.");
    using var fixture = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures/planar-bend-native.json")));
    var native = fixture.RootElement.GetProperty("nativePositions").EnumerateArray()
        .Select(p => new System.Numerics.Vector3(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle())).ToArray();
    float maxError = 0;
    foreach (var p in fixture.RootElement.GetProperty("sourcePositions").EnumerateArray())
    {
        var actual = bend!.Apply(new(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle()));
        var point = new System.Numerics.Vector3(actual.X, actual.Y, actual.Z);
        maxError = Math.Max(maxError, native.Min(n => System.Numerics.Vector3.Distance(point, n)));
    }
    Require(maxError < .01f, $"Preview diverged from native mesh by {maxError} metres.");
    Console.WriteLine($"Native bend maximum vertex distance: {maxError:F6} m");
    layer.Transforms = [layer.Transforms[0], layer.Transforms[0]];
    Require(!CrystalDeformation.TryCreate(layer, out _), "Unverified multiple control segments must be explicit.");
    layer = NativeBend(); layer.Transform = layer.Transform with { XX = float.NaN };
    Require(!CrystalDeformation.TryCreate(layer, out _), "Nonfinite frames accepted.");
});

Check("deformation respects layer and group masks without changing source geometry", () =>
{
    var selected = new CPlugCrystal.Part(); var other = new CPlugCrystal.Part();
    var points = new Vec3[] { new(16, 1, 8), new(16, 2, 8), new(15, 1, 8) };
    CPlugCrystal.Face Face(CPlugCrystal.Part part) => new(
        [new(0, new Vec2(), new Vec2()), new(1, new Vec2(), new Vec2()), new(2, new Vec2(), new Vec2())], part,
        new CPlugCrystal.Material { MaterialName = "test" }, null);
    var crystal = new CPlugCrystal.Crystal { Positions = points, Groups = [selected, other], Faces = [Face(selected), Face(other)] };
    var geometry = new CPlugCrystal.GeometryLayer { LayerId = "selected", IsVisible = true, IsEnabled = true,
        Crystal = crystal, GroupIndices = [7, 9] };
    var bend = NativeBend(); bend.Mask = [new() { LayerId = "selected", GroupIndex = 7 }];
    var item = new CGameItemModel { EntityModelEdition = new CGameCommonItemEntityModelEdition {
        MeshCrystal = new CPlugCrystal { Layers = [geometry, bend] } } };
    var preview = ItemScene.Build(item, 0).Preview;
    Require(!Has(preview, "edition-deformation"), "Measured control layout still reported unsupported.");
    Require(!preview.Geometry[0].Positions.SnapshotEquals(preview.Geometry[1].Positions), "Selected and unselected groups both unchanged or both transformed.");
    Require(points[0] == new Vec3(16, 1, 8), "Authored positions mutated.");
    bend.IsEnabled = false;
    var disabled = ItemScene.Build(item, 0).Preview;
    Require(disabled.Geometry[0].Positions.SnapshotEquals(disabled.Geometry[1].Positions), "Disabled modifier changed geometry.");
    bend.IsEnabled = true; bend.Mask[0].LayerId = "other-layer";
    var unrelated = ItemScene.Build(item, 0).Preview;
    Require(unrelated.Geometry[0].Positions.SnapshotEquals(unrelated.Geometry[1].Positions), "Unrelated layer mask changed geometry.");
});

Console.WriteLine($"{passed} passed, {failed} failed.");
return failed == 0 ? 0 : 1;

void Check(string name, Action test)
{
    try { test(); passed++; Console.WriteLine($"PASS: {name}"); }
    catch (Exception ex) { failed++; Console.Error.WriteLine($"FAIL: {name}: {ex}"); }
}
static bool Has(ItemScenePreview scene, string code) => scene.Diagnostics.Any(x => x.Code == code);
static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
static void Near(IEnumerable<float> actual, params float[] expected)
{
    var values = actual.ToArray();
    Require(values.Length == expected.Length && values.Zip(expected).All(x => MathF.Abs(x.First - x.Second) < .0001f),
        $"Expected [{string.Join(',', expected)}], got [{string.Join(',', values)}]");
}
static Quat Z90() => new(0, 0, MathF.Sqrt(.5f), MathF.Sqrt(.5f));
static CPlugCrystal.DeformationLayer NativeBend() => new()
{
    IsEnabled = true, Box = new(16, 8.999998f, 16.003601f, 16.000256f, 8.999998f, 16.00058f),
    Transform = new(-2.673125e-8f, -2.2486588e-9f, -1, 0, 1, -2.2486588e-9f, 1, -6.010946e-17f, -2.673125e-8f, 32.000256f, 8.999998f, 16.003601f),
    Transforms = [new(-.9999995f, 0, -2.8610225e-6f, 0, 1, 0, 2.8610225e-6f, 0, -.9999995f, -47.997986f, 8.999999f, -63.999077f)]
};
static CPlugVisualIndexedTriangles CpuVisual() => new() { Vertices = [Vertex(new(1, 0, 0)), Vertex(new(0, 1, 0)), Vertex(Vec3.Zero)], IndexBuffer = new() { Indices = [0, 1, 2] } };
static CPlugSurface ReopenSurface(CPlugSurface.Mesh mesh)
{
    var surface = new CPlugSurface { Surf = mesh };
    surface.CreateChunk<CPlugSurface.Chunk0900C003>().Version = 2;
    using var stream = new MemoryStream();
    new Gbx<CPlugSurface>(surface) { BodyCompression = GbxCompression.Uncompressed }.Save(stream);
    stream.Position = 0;
    return Gbx.Parse<CPlugSurface>(stream).Node;
}
static CPlugPrefab.EntRef Ent(CMwNod? model, Vec3 position = default, Quat? rotation = null) =>
    new() { Model = model, Position = position, Rotation = rotation ?? new Quat(0, 0, 0, 1) };
static CPlugVisual3D.Vertex Vertex(Vec3 p) => new(p, new Vec3(1, 0, 0), null, null, null, null, null);
static CPlugVisual.TexCoordSet TexCoords(float x) => new() { TexCoords = new[] {
    new CPlugVisual.TexCoord(new Vec2(x, 0), null, null), new CPlugVisual.TexCoord(new Vec2(0, 1), null, null),
    new CPlugVisual.TexCoord(new Vec2(1, 1), null, null) } };
static CPlugVisualIndexedTriangles Visual() => new() {
    VertexStreams = new() { new CPlugVertexStream {
        Positions = new[] { new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 0) },
        Normals = new[] { new Vec3(1, 0, 0), new Vec3(1, 0, 0), new Vec3(1, 0, 0) },
        UVs = new() { [0] = new[] { new Vec2(0, 0), new Vec2(1, 0), new Vec2(0, 1) },
            [1] = new[] { new Vec2(.25f, .25f), new Vec2(.5f, .25f), new Vec2(.25f, .5f) } } } },
    IndexBuffer = new CPlugIndexBuffer { Indices = new[] { 0, 1, 2 } } };
static CPlugSolid2Model Solid() => new() { Visuals = new CPlugVisual[] { Visual() },
    CustomMaterials = new[] { new CPlugSolid2Model.Material { MaterialName = "synthetic" } },
    ShadedGeoms = new[] { new CPlugSolid2Model.ShadedGeom { VisualIndex = 0, MaterialIndex = 0, LodMask = 1 } } };






