using GBX.NET;
using GBX.NET.Engines.GameData;
using GBX.NET.Engines.Plug;
using GBX.NET.Engines.Meta;
using System.Text.Json;

static class TriggerArrayLab
{
    // Source is the already-tested C-series visual mover with parked collision.
    public static void Run(string source, string mode, string output)
    {
        if(mode is not ("Array" or "PhasedArray" or "SharedShape" or "ArrayNone" or "SharedGhost" or "GhostControl"))throw new ArgumentException("Unknown experiment");
        var doc=Gbx.Parse<CGameItemModel>(source);var item=doc.Node;
        var prefab=(CPlugPrefab)item.EntityModel!;
        var ents=prefab.Ents.ToList();var triggerEnt=ents.Single(e=>e.Model is NPlugTrigger_SWaypoint);
        var trigger=(NPlugTrigger_SWaypoint)triggerEnt.Model!;
        // Narrow each gate to +/- 2m so the three array locations do not overlap.
        var surface=trigger.TriggerShape!;var mesh=(CPlugSurface.Mesh)surface.Surf!;
        mesh.Vertices=mesh.Vertices.Select(v=>new Vec3(v.X*.15f,v.Y,v.Z)).ToArray();
        trigger.NoRespawn=false;
        if(mode=="ArrayNone")trigger.Type=NPlugTrigger_SWaypoint.EGameItemWaypointType.None;
        if(mode is "SharedGhost" or "GhostControl")
        {
            surface.Materials=[new(){SurfaceId=CPlugSurface.MaterialId.NotCollidable}];
            foreach(var chunk in surface.Chunks.OfType<CPlugSurface.Chunk0900C003>())
            {
                chunk.U04=[(ushort)CPlugSurface.MaterialId.NotCollidable];
                chunk.U02=[(ushort)CPlugSurface.MaterialId.NotCollidable];
            }
        }
        if(mode is "SharedShape" or "SharedGhost")
        {
            var body=ents.Select(e=>e.Model).OfType<CPlugDynaObjectModel>().Single();
            body.StaticShape=body.DynaShape=surface;
            // Same node identity, not a shape copy. Physical contact must be
            // checked from vehicle telemetry before interpreting trigger counts.
        }
        else if(mode!="GhostControl")
        {
            ents.Remove(triggerEnt);
            for(int i=0;i<3;i++)ents.Add(new CPlugPrefab.EntRef{
                Model=trigger,Position=new(triggerEnt.Position.X+i*16,triggerEnt.Position.Y,triggerEnt.Position.Z),Rotation=triggerEnt.Rotation,
                Params=mode=="PhasedArray"?new NPlugDynaObjectModel_SInstanceParams{Version=1,PeriodSc=8,PeriodScMax=8,Phase01=i*.25f,Phase01Max=i*.25f,IsKinematic=true}:null
            });
        }
        prefab.Ents=ents.ToArray();item.Name="TMIS_ExpE_"+mode;
        item.Ident=new("TMIS_Experimental\\"+item.Name+".Item.Gbx",26,"TM_Item_Studio");item.ArchetypeRef="";
        Directory.CreateDirectory(output);var file=Path.Combine(output,item.Name+".Item.Gbx");doc.Save(file);
        var parsed=Gbx.Parse<CGameItemModel>(file).Node;var graph=(CPlugPrefab)parsed.EntityModel!;
        var triggers=graph.Ents.Where(e=>e.Model is NPlugTrigger_SWaypoint).ToArray();
        if(triggers.Length!=(mode is "SharedShape" or "SharedGhost" or "GhostControl"?1:3))throw new Exception("Trigger count changed");
        if(mode is "SharedShape" or "SharedGhost"&&!ReferenceEquals(((NPlugTrigger_SWaypoint)triggers[0].Model!).TriggerShape,graph.Ents.Select(e=>e.Model).OfType<CPlugDynaObjectModel>().Single().DynaShape))throw new Exception("Lost shared shape identity");
        File.WriteAllText(file+".json",JsonSerializer.Serialize(new{mode,file,triggers=triggers.Length,roundtrip=true,gameplay="unproven"}));
        Console.WriteLine(file);
    }
}
