using System.Runtime.InteropServices;
using static System.Runtime.InteropServices.Marshal;

unsafe sealed class Renderer : IDisposable
{
    [DllImport("d3d11")]
    static extern int D3D11CreateDevice(nint adapter,int driver,nint software,int flags,nint levels,int count,int sdk,out nint device,out int feature,out nint context);
    [DllImport("d3dcompiler_47")]
    static extern int D3DCompile(byte[] data,nuint length,nint name,nint macros,nint include,string entry,string target,int flags,int flags2,out nint blob,out nint error);
    static nint Slot(nint obj,int index)=>(*(nint**)obj)[index];
    readonly List<nint> resources=new();
    nint Own(nint p){resources.Add(p);return p;}
    readonly nint dev,ctx,vb,ib,cb,vs,ps,layout,blend,readDepth,raster;
    readonly nint silk,twoSided;
    readonly Scene scene=new();
    nint color,depth,rtv,dsv,resolved,staging;
    int size,permanent;
    const int BGRA=87;

    nint Create(int slot,void* desc,void* data=null)
    {
        nint obj;
        ThrowExceptionForHR(((delegate* unmanaged<nint,void*,void*,nint*,int>)Slot(dev,slot))(dev,desc,data,&obj));
        return Own(obj);
    }
    nint State(int slot,void* desc)
    {
        nint obj;
        ThrowExceptionForHR(((delegate* unmanaged<nint,void*,nint*,int>)Slot(dev,slot))(dev,desc,&obj));
        return Own(obj);
    }
    nint Buffer(int length,int bind,void* data)
    {
        int* desc=stackalloc int[]{length,0,bind,0,0,0};
        nint* init=stackalloc nint[]{(nint)data,0};
        return Create(3,desc,data==null?null:init);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Element(nint name,int format,int offset)
    {
        public nint Name=name;
        public int Index=0,Format=format,Slot=0,Offset=offset,Classification=0,Step=0;
    }
    nint Shader(string entry,string profile,int index,out nint input)
    {
        input=0;
        var source=Scene.Resource("shader");
        int hr=D3DCompile(source,(nuint)source.Length,0,0,0,entry,profile,0,0,out var blob,out var err);
        static nint Read(nint p,int slot)=>((delegate* unmanaged<nint,nint>)Slot(p,slot))(p);
        if(err!=0)
        {
            string? msg=PtrToStringAnsi(Read(err,3));
            Release(err);
            if(hr<0) throw new InvalidOperationException(msg);
        }
        ThrowExceptionForHR(hr);
        nint ptr=Read(blob,3),len=Read(blob,4),shader;
        ThrowExceptionForHR(((delegate* unmanaged<nint,nint,nint,nint,nint*,int>)Slot(dev,index))(dev,ptr,len,0,&shader));
        if(index==12)
        {
            Element* e=stackalloc Element[]{
                new(StringToHGlobalAnsi("POSITION"),6,0),new(StringToHGlobalAnsi("COLOR"),2,12),
                new(StringToHGlobalAnsi("NORMAL"),6,28),new(StringToHGlobalAnsi("BLENDINDICES"),42,40),
                new(StringToHGlobalAnsi("TEXCOORD"),41,44)};
            nint obj;
            hr=((delegate* unmanaged<nint,Element*,int,nint,nint,nint*,int>)Slot(dev,11))(dev,e,5,ptr,len,&obj);
            for(int i=0;i<5;i++) FreeHGlobal(e[i].Name);
            ThrowExceptionForHR(hr);
            input=Own(obj);
        }
        Release(blob);
        return Own(shader);
    }
    public Renderer()
    {
        if(D3D11CreateDevice(0,1,0,32,0,0,7,out dev,out int feature,out ctx)<0||feature<0xb000)
        {
            if(ctx!=0) Release(ctx);
            if(dev!=0) Release(dev);
            ThrowExceptionForHR(D3D11CreateDevice(0,5,0,32,0,0,7,out dev,out _,out ctx));
        }
        Own(dev); Own(ctx);
        fixed(Vertex* v=scene.Vertices) vb=Buffer(scene.Vertices.Length*sizeof(Vertex),1,v);
        fixed(int* i=scene.Indices) ib=Buffer(scene.Indices.Length*4,2,i);
        cb=Buffer(scene.World.Length*64,4,null);
        vs=Shader("VS","vs_5_0",12,out layout);
        ps=Shader("PS","ps_5_0",15,out _);
        int* rs=stackalloc int[]{3,3,1,0,0,0,1,0,1,0};
        raster=State(22,rs);
        int* ds=stackalloc int[]{1,0,2,0,65535,1,1,1,8,1,1,1,8};
        readDepth=State(21,ds);
        int* bs=stackalloc int[66];
        new Span<int>(bs,66).Clear();
        for(int k=0;k<8;k++) new int[]{1,2,6,1,2,6,1,15}.CopyTo(new Span<int>(bs+2+k*8,8));
        blend=State(20,bs);
        rs[1]=1;
        twoSided=State(22,rs);
        silk=Buffer(scene.Silk.Data.Length*sizeof(Vertex),1,null);
        permanent=resources.Count;
    }
    void Free(int keep)
    {
        for(int i=resources.Count-1;i>=keep;i--) Release(resources[i]);
        resources.RemoveRange(keep,resources.Count-keep);
    }
    public void Dispose()=>Free(0);
    nint Texture(int format,int samples,int bind,int usage=0)
    {
        int* desc=stackalloc int[]{size,size,1,1,format,samples,0,usage,bind,usage==3?0x20000:0,0};
        return Create(5,desc);
    }
    void Resize(int n)
    {
        Free(permanent);
        size=n;
        color=Texture(BGRA,4,32);
        depth=Texture(45,4,64);
        rtv=Create(9,(void*)color);
        dsv=Create(10,(void*)depth);
        resolved=Texture(BGRA,1,0);
        staging=Texture(BGRA,1,0,3);
    }
    nint C(int slot)=>Slot(ctx,slot);
    void Draw(int count,int start)=>((delegate* unmanaged<nint,int,int,int,void>)C(12))(ctx,count,start,0);
    void Transparency(nint b,nint d)
    {
        ((delegate* unmanaged<nint,nint,nint,int,void>)C(35))(ctx,b,0,-1);
        ((delegate* unmanaged<nint,nint,int,void>)C(36))(ctx,d,0);
    }
    public float Extent=>scene.World[160].M24;
    public void Render(Pose pose,int n,nint destination,int pitch,float extent=Scene.FixedExtent)
    {
        if(size!=n) Resize(n);
        if(pose.PeekSide is < -1 or > 1)throw new ArgumentOutOfRangeException(nameof(pose.PeekSide));
        scene.Animate(pose);
        scene.World[160].M24=extent;
        scene.World[161].M23=pose.HudAlpha; // secondPhase, peekSide, hudAlpha, padding
        fixed(void* p=scene.World)
            ((delegate* unmanaged<nint,nint,int,nint,void*,int,int,void>)C(48))(ctx,cb,0,0,p,0,0);
        nint target=rtv,constant=cb,vertices=vb;
        int stride=sizeof(Vertex),offset=0;
        float* viewport=stackalloc float[]{0,0,n,n,0,1};
        float* clear=stackalloc float[]{0,0,0,0};
        ((delegate* unmanaged<nint,int,nint*,nint,void>)C(33))(ctx,1,&target,dsv);
        ((delegate* unmanaged<nint,nint,float*,void>)C(50))(ctx,rtv,clear);
        ((delegate* unmanaged<nint,nint,int,float,int,void>)C(53))(ctx,dsv,1,1f,0);
        ((delegate* unmanaged<nint,nint,void>)C(43))(ctx,raster);
        ((delegate* unmanaged<nint,int,float*,void>)C(44))(ctx,1,viewport);
        ((delegate* unmanaged<nint,nint,void>)C(17))(ctx,layout);
        ((delegate* unmanaged<nint,int,int,nint*,int*,int*,void>)C(18))(ctx,0,1,&vertices,&stride,&offset);
        ((delegate* unmanaged<nint,nint,int,int,void>)C(19))(ctx,ib,42,0);
        ((delegate* unmanaged<nint,int,void>)C(24))(ctx,4);
        ((delegate* unmanaged<nint,nint,nint,int,void>)C(11))(ctx,vs,0,0);
        ((delegate* unmanaged<nint,nint,nint,int,void>)C(9))(ctx,ps,0,0);
        ((delegate* unmanaged<nint,int,int,nint*,void>)C(7))(ctx,0,1,&constant);
        ((delegate* unmanaged<nint,int,int,nint*,void>)C(16))(ctx,0,1,&constant);
        Transparency(0,0);
        Draw(scene.Solid+(pose.ShowGoggles?scene.Frames:0),0);
        Transparency(blend,readDepth);
        int start=scene.Solid+scene.Frames+(pose.ShowGoggles?0:scene.Glass);
        Draw(scene.Indices.Length-start,start);
        fixed(Vertex* data=scene.Silk.Data)
            ((delegate* unmanaged<nint,nint,int,nint,void*,int,int,void>)C(48))(ctx,silk,0,0,data,0,0);
        vertices=silk;
        ((delegate* unmanaged<nint,nint,void>)C(43))(ctx,twoSided);
        ((delegate* unmanaged<nint,int,int,nint*,int*,int*,void>)C(18))(ctx,0,1,&vertices,&stride,&offset);
        ((delegate* unmanaged<nint,int,int,void>)C(13))(ctx,scene.Silk.Count,0);
        ((delegate* unmanaged<nint,int,nint*,nint,void>)C(33))(ctx,0,null,0);
        ((delegate* unmanaged<nint,nint,int,nint,int,int,void>)C(57))(ctx,resolved,0,color,0,BGRA);
        ((delegate* unmanaged<nint,nint,nint,void>)C(47))(ctx,staging,resolved);
        nint* map=stackalloc nint[2];
        ThrowExceptionForHR(((delegate* unmanaged<nint,nint,int,int,int,nint*,int>)C(14))(ctx,staging,0,1,0,map));
        for(int y=0;y<n;y++)
            System.Buffer.MemoryCopy((void*)(map[0]+y*(int)map[1]),(void*)(destination+y*pitch),n*4,n*4);
        ((delegate* unmanaged<nint,nint,int,void>)C(15))(ctx,staging,0);
    }
}
