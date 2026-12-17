using System.Numerics;
using System.Text.Json;
using System.Runtime.InteropServices;
using M = System.Numerics.Matrix4x4;

record struct Vertex(Vector3 Position, Vector4 Color, Vector3 Normal, uint Joint, float Kind);
record struct Pose(float Yaw=0,float Pitch=0,float Roll=0,float Bob=0,float Lag=0,float Time=0,
    Vector4 Face=default,float Blink=0,float Yawn=0,float Boost=0,float Drift=0,float Thrust=0,Vector2 DragVelocity=default,Vector3 Extra=default,float WingOpen=0,Vector2 Gaze=default,int Mood=0,Vector2 Music=default,DateTime? Clock=null,Vector2 Impulse=default,float Dash=0,int PeekSide=0,bool ShowRibbon=true,bool ShowGoggles=true,float HudAlpha=0);

sealed class Scene
{
    record Node(string Name,M Local,int Parent);
    readonly List<Node> tree=new();
    public readonly Vertex[] Vertices;
    public readonly int[] Indices;
    public readonly int Solid,Frames,Glass;
    public readonly M[] World;
    public static byte[] Resource(string name)
    {
        using var stream=typeof(Scene).Assembly.GetManifestResourceStream(name)!;
        using var buffer=new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
    public Scene()
    {
        var bytes=Resource("pet");
        int len=BitConverter.ToInt32(bytes,12);
        using var doc=JsonDocument.Parse(bytes.AsMemory(20,len));
        var glb=doc.RootElement;
        JsonElement Get(string key,int index)=>glb.GetProperty(key)[index];
        ReadOnlySpan<T> Data<T>(int index,int type) where T:unmanaged
        {
            var a=Get("accessors",index);
            var v=Get("bufferViews",a.GetProperty("bufferView").GetInt32());
            if(a.GetProperty("componentType").GetInt32()!=type || v.TryGetProperty("byteStride",out _))
                throw new InvalidDataException();
            int Offset(JsonElement e)=>e.TryGetProperty("byteOffset",out var o)?o.GetInt32():0;
            return MemoryMarshal.Cast<byte,T>(bytes.AsSpan(28+len+Offset(a)+Offset(v),a.GetProperty("count").GetInt32()*Marshal.SizeOf<T>()));
        }
        Vector3 Vec(JsonElement n,string key,Vector3 fallback)=>n.TryGetProperty(key,out var v)?
            new(v[0].GetSingle(),v[1].GetSingle(),v[2].GetSingle()):fallback;
        float Gamma(float c)=>c<=.0031308f?12.92f*c:1.055f*MathF.Pow(c,1/2.4f)-.055f;
        var vertices=new List<Vertex>();
        var solid=new List<int>();
        var frames=new List<int>();
        var glass=new List<int>();
        var jets=new List<(int layer,int[] data)>();
        void Visit(int id,int parent)
        {
            var n=Get("nodes",id);
            string name=n.GetProperty("name").GetString()!;
            if(name.StartsWith("Eye")||name=="Smile") return;
            var local=M.CreateScale(Vec(n,"scale",Vector3.One));
            if(n.TryGetProperty("rotation",out var r))
                local*=M.CreateFromQuaternion(new(Vec(n,"rotation",default),r[3].GetSingle()));
            int joint=tree.Count;
            tree.Add(new(name,local*M.CreateTranslation(Vec(n,"translation",default)),parent));
            if(n.TryGetProperty("mesh",out var mesh))
            foreach(var p in Get("meshes",mesh.GetInt32()).GetProperty("primitives").EnumerateArray())
            {
                var mat=Get("materials",p.GetProperty("material").GetInt32());
                var attr=p.GetProperty("attributes");
                var pos=Data<Vector3>(attr.GetProperty("POSITION").GetInt32(),5126);
                var normals=Data<Vector3>(attr.GetProperty("NORMAL").GetInt32(),5126);
                var colors=attr.TryGetProperty("COLOR_0",out var ci)?Data<Vector4>(ci.GetInt32(),5126):default;
                bool jet=mat.TryGetProperty("alphaMode",out var mode)&&mode.GetString()=="BLEND";
                var rgb=Vec(mat,"emissiveFactor",Vector3.One);
                float shade=mat.GetProperty("name").GetString() switch {
                    "Ink" or "Ion"=>0,"Screen"=>.65f,"Porcelain"=>.22f,
                    "Azure"=>.45f,"Armor" or "PilotSlate"=>.56f,"PilotTrim"=>.42f,"Joint"=>.5f,_=>.25f};
                var factor=Vec(mat.GetProperty("pbrMetallicRoughness"),"baseColorFactor",Vector3.One);
                int pilot=name.StartsWith("GoggleLens_")?12:name.StartsWith("Goggle")?11:0;
                int start=vertices.Count;
                for(int i=0;i<pos.Length;i++)
                {
                    Vector4 c=colors.IsEmpty?new(rgb,1):colors[i]*new Vector4(factor,1);
                    vertices.Add(new(pos[i],new(Gamma(c.X),Gamma(c.Y),Gamma(c.Z),jet?c.W:shade),normals[i],
                        (uint)joint,jet?2:name=="Display"?1:name.StartsWith("EarLight_")?2.5f:pilot));
                }
                var indices=Data<ushort>(p.GetProperty("indices").GetInt32(),5123).ToArray().Select(i=>start+i).ToArray();
                if(jet) jets.Add((mat.GetProperty("name").GetString() switch {
                    "FlameMesh"=>0,"Glow"=>1,"Jet"=>2,"HeatCore"=>4,_=>3},indices));
                else (pilot==12?glass:pilot==11?frames:solid).AddRange(indices);
            }
            if(n.TryGetProperty("children",out var children))
                foreach(var child in children.EnumerateArray()) Visit(child.GetInt32(),joint);
        }
        Visit(Get("scenes",0).GetProperty("nodes")[0].GetInt32(),-1);
        var membrane=new List<int>();
        Wing.Build(vertices,solid,membrane,(uint)tree.FindIndex(n=>n.Name=="BodyPivot"));
        Solid=solid.Count;
        Frames=frames.Count;
        Glass=glass.Count;
        solid.AddRange(frames);
        solid.AddRange(glass);
        Vertices=vertices.ToArray();
        Indices=solid.Concat(jets.OrderBy(x=>x.layer).SelectMany(x=>x.data)).Concat(membrane).ToArray();
        World=new M[162];
    }
    public const float FixedExtent = 11.2f;
    public readonly Ribbon Silk=new();
    public void Animate(Pose p)
    {
        const float rad=MathF.PI/180;
        for(int i=0;i<tree.Count;i++)
        {
            var n=tree[i];
            M motion=M.Identity;
            if(n.Name=="PetRoot") motion=M.CreateTranslation(p.Drift,p.Bob,0);
            if(n.Name=="BodyPivot") motion=M.CreateRotationX(rad*p.Pitch)*M.CreateRotationY(rad*p.Yaw)*M.CreateRotationZ(rad*p.Roll);
            if(n.Name.StartsWith("HornJoint")) motion=M.CreateRotationZ(rad*p.Lag*(n.Name.EndsWith("_L")?1:.92f));
            if(n.Name.StartsWith("FlameSocket"))
            {
                float phase=i*2.137f;
                float noise=.063f*MathF.Sin(p.Time*(30+i*.06f)+phase)+.041f*MathF.Sin(p.Time*53+phase*3);
                float side=tree[n.Parent].Name.EndsWith("_L")?1:-1;
                motion=M.CreateScale(1,Math.Clamp(1+noise+p.Thrust+side*(p.Yaw*.003f+p.Boost)-.26f*p.Face.W,.53f,1.74f),1);
            }
            World[i]=motion*n.Local*(n.Parent<0?M.Identity:World[n.Parent]);
        }
        World[159]=M.Identity;
        Silk.Update(p,World[1]);
        World[160]=new(p.Face.X,p.Face.Y,p.Face.Z,p.Face.W,p.Blink,p.Yawn,p.Time,FixedExtent,p.Extra.X,p.Extra.Y,p.Extra.Z,p.WingOpen,p.Gaze.X,p.Gaze.Y,p.Mood,p.Dash);
        World[161]=new(p.Music.X,p.Music.Y,p.Clock?.Hour??0,p.Clock?.Minute??0,
            (p.Clock?.Millisecond??0)/1000f,p.PeekSide,0,0,0,0,0,0,0,0,0,0);
    }
}
