using System.Numerics;
using System.Reflection;
using System.Text.Json;
using GBX.NET;
using GBX.NET.Engines.GameData;
using GBX.NET.Engines.Plug;
using KC=GBX.NET.Engines.Meta.NPlugDyna_SKinematicConstraint;

static class TypeGallery
{
    sealed class Mesh
    {
        public List<Vec3> Positions = [], Normals = [];
        public List<int> Indices = [];
        public void Box(float x,float y,float z,float a,float b,float c)
        {
            Vector3[] vertices=[new(-a,-b,-c),new(a,-b,-c),new(a,b,-c),new(-a,b,-c),new(-a,-b,c),new(a,-b,c),new(a,b,c),new(-a,b,c)];
            foreach(var face in new[]{new[]{0,3,2,1},new[]{4,5,6,7},new[]{0,4,7,3},new[]{1,2,6,5},new[]{0,1,5,4},new[]{3,7,6,2}})
            {
                var normal=Vector3.Normalize(Vector3.Cross(vertices[face[1]]-vertices[face[0]],vertices[face[2]]-vertices[face[0]]));
                int offset=Positions.Count;
                foreach(int i in face){var p=vertices[i]+new Vector3(x,y,z);Positions.Add(new(p.X,p.Y,p.Z));Normals.Add(new(normal.X,normal.Y,normal.Z));}
                Indices.AddRange([offset,offset+1,offset+2,offset,offset+2,offset+3]);
            }
        }
    }
    public static void Run(string sourceFile,string gameData,string output)
    {
        Directory.CreateDirectory(output);var results=new List<object>();
        foreach(var type in Enum.GetValues<CGameItemModel.EItemType>())
        {
            if(type==CGameItemModel.EItemType.Block)
            {
                results.Add(new{type=type.ToString(),parsed=false,reason="Requires a valid native CGameBlockItem graph and block placement. The fabricated archetype probe crashed and is excluded."});
                continue;
            }
            try
            {
                var doc=Gbx.Parse<CGameItemModel>(sourceFile);var item=doc.Node;
                var prefab=(CPlugPrefab)item.EntityModel!;
                var body=(CPlugDynaObjectModel)prefab.Ents.First(e=>e.Model is CPlugDynaObjectModel).Model!;
                var solid=(CPlugSolid2Model)body.Mesh!;var mesh=new Mesh();
                void B(float x,float y,float z,float a,float b,float c)=>mesh.Box(x,y,z,a,b,c);
                switch(type)
                {
                    case CGameItemModel.EItemType.PickUp:
                        B(0,2,0,.3f,1.6f,1.6f);B(0,2,0,.5f,.4f,2);B(0,2,0,.5f,2,.4f);break;
                    case CGameItemModel.EItemType.Cannon:case CGameItemModel.EItemType.Turret:
                        B(0,.5f,0,2,.5f,2);B(0,1.8f,0,.5f,1,.5f);B(0,3,1.5f,.6f,.6f,2.5f);B(0,3,4.2f,.9f,.9f,.2f);break;
                    case CGameItemModel.EItemType.Wagon:case CGameItemModel.EItemType.Vehicle:
                        B(0,1,0,1.8f,.4f,3);B(0,2,-1,1.7f,.6f,1.5f);foreach(int x in new[]{-1,1})foreach(int z in new[]{-1,1})B(x*1.9f,.6f,z*2,.3f,.6f,.6f);break;
                    case CGameItemModel.EItemType.Character:
                        B(0,3,0,.8f,1,.5f);B(0,4.6f,0,.6f,.6f,.6f);foreach(int sign in new[]{-1,1}){B(sign*.5f,1,0,.3f,1,.3f);B(sign*1.2f,2.8f,0,.3f,1,.3f);}break;
                    case CGameItemModel.EItemType.Decal:
                        B(0,.08f,0,3,.08f,.5f);B(0,.08f,0,.5f,.08f,3);break;
                    case CGameItemModel.EItemType.Spot:
                        B(0,.1f,0,2,.1f,2);B(0,2,0,.15f,2,.15f);B(0,4,0,1,.1f,1);break;
                    case CGameItemModel.EItemType.Group:
                        B(-2,1,0,.8f,1,.8f);B(0,2,0,.8f,2,.8f);B(2,3,0,.8f,3,.8f);break;
                    case CGameItemModel.EItemType.EntitySpawner:
                        B(0,.3f,0,2,.3f,2);foreach(int sign in new[]{-1,1})B(sign*2,2,0,.25f,2,.25f);B(0,4,0,2,.25f,.25f);break;
                    default:B(0,1,0,2,1,2);B(0,2.5f,0,1,.5f,1);break;
                }
                var visual=(CPlugVisualIndexedTriangles)solid.Visuals![0];var stream=visual.VertexStreams[0];
                foreach(var declaration in stream.DataDecls)declaration.Data=null;
                stream.Positions=mesh.Positions.ToArray();stream.Normals=mesh.Normals.ToArray();stream.VertexCount=mesh.Positions.Count;
                foreach(var key in stream.UVs.Keys.ToArray())stream.UVs[key]=mesh.Positions.Select(p=>new Vec2(p.X,p.Z)).ToArray();
                stream.TangentUs=mesh.Normals.Select(n=>{var normal=new Vector3(n.X,n.Y,n.Z);var t=Vector3.Normalize(Vector3.Cross(normal,Math.Abs(normal.Y)<.9f?Vector3.UnitY:Vector3.UnitZ));return new Vec3(t.X,t.Y,t.Z);}).ToArray();
                stream.TangentVs=mesh.Normals.Select((n,i)=>{var u=stream.TangentUs[i];var t=Vector3.Cross(new(n.X,n.Y,n.Z),new(u.X,u.Y,u.Z));return new Vec3(t.X,t.Y,t.Z);}).ToArray();
                visual.VertexStreams=[stream];visual.IndexBuffer=new(){Indices=mesh.Indices.ToArray()};visual.IndexBuffer.CreateChunk<CPlugIndexBuffer.Chunk09057000>();
                visual.BoundingBox=new(0,2,0,6,6,6);typeof(CPlugVisual).GetProperty("Count",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(visual,stream.VertexCount);
                solid.Visuals=new(new CPlugVisual[]{visual});solid.ShadedGeoms=[new(){VisualIndex=0,MaterialIndex=0,LodMask=1}];
                foreach(var constraint in prefab.Ents.Select(e=>e.Model).OfType<KC>()){constraint.TransMin=constraint.TransMax=0;constraint.AngleMinDeg=constraint.AngleMaxDeg=0;}
                item.ItemType=type;item.WaypointType=CGameItemModel.EWaypointType.None;
                Save(doc,type.ToString(),"procedural type-specific model; native category behavior unproven");
                if(type is CGameItemModel.EItemType.Vehicle or CGameItemModel.EItemType.Character)
                {
                    var native=Path.Combine(gameData,type==CGameItemModel.EItemType.Vehicle?"Vehicles/Items/Cars/CarSport.Item.Gbx":"ShootMania/Items/Characters/CharacterPilot.Item.gbx");
                    Save(Gbx.Parse<CGameItemModel>(native),type+"_Native","original GameData entity graph; external game dependencies retained");
                }
                void Save(Gbx<CGameItemModel> document,string label,string description)
                {
                    document.Node.Name="TMIS_Lab_"+label;document.Node.Ident=new("TMIS_ItemTypeLab\\"+document.Node.Name+".Item.Gbx",26,"TM_Item_Studio");document.Node.ArchetypeRef="";
                    var file=Path.Combine(output,document.Node.Name+".Item.Gbx");document.Save(file);var reparse=Gbx.Parse<CGameItemModel>(file).Node;
                    results.Add(new{type=type.ToString(),label,file=Path.GetFileName(file),description,parsed=true,model=reparse.EntityModel?.GetType().Name,edition=reparse.EntityModelEdition?.GetType().Name});
                }
            }
            catch(Exception error){results.Add(new{type=type.ToString(),parsed=false,error=error.Message});}
        }
        File.WriteAllText(Path.Combine(output,"type-manifest.json"),JsonSerializer.Serialize(results,new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine(JsonSerializer.Serialize(results));
    }
}
