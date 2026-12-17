using System.Numerics;
using System.Runtime.InteropServices;

sealed unsafe class AudioMeter : IDisposable
{
    [DllImport("ole32")] static extern int CoCreateInstance(in Guid cls,nint outer,int context,in Guid iid,out nint result);
    [DllImport("ole32")] static extern int CoInitializeEx(nint reserved,int flags);
    [DllImport("ole32")] static extern void CoUninitialize();
    readonly bool initialized=CoInitializeEx(0,2)>=0;
    readonly List<nint> meters=new();
    bool disposed;
    long retry;
    float env=.05f,slowAvg;
    static nint Slot(nint obj,int index)=>(*(nint**)obj)[index];
    void Connect()
    {
        Release();
        nint enumerator=0,collection=0;
        try
        {
            if(CoCreateInstance(new("BCDE0395-E52F-467C-8E3D-C4579291692E"),0,23,
                new("A95664D2-9614-4F35-A746-DE8DB63617E6"),out enumerator)<0)return;
            // EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE)
            if(((delegate* unmanaged[Stdcall]<nint,int,uint,out nint,int>)Slot(enumerator,3))(enumerator,0,1,out collection)<0)return;
            if(((delegate* unmanaged[Stdcall]<nint,out uint,int>)Slot(collection,3))(collection,out uint count)<0)return;
            Guid iid=new("C02216F6-8C67-4B5B-9D00-D008E73E0064");
            for(uint i=0;i<count;i++)
            {
                if(((delegate* unmanaged[Stdcall]<nint,uint,out nint,int>)Slot(collection,4))(collection,i,out nint device)<0)continue;
                try
                {
                    if(((delegate* unmanaged[Stdcall]<nint,Guid*,int,nint,out nint,int>)Slot(device,3))(device,&iid,23,0,out nint meter)>=0)
                        meters.Add(meter);
                }
                finally { Marshal.Release(device); }
            }
        }
        finally
        {
            if(collection!=0)Marshal.Release(collection);
            if(enumerator!=0)Marshal.Release(enumerator);
        }
    }
    public float Peak()
    {
        if(disposed)return 0;
        try
        {
            long now=Environment.TickCount64;
            if(meters.Count==0&&now>=retry)
            {
                Connect();
                retry=meters.Count==0?now+5000:0;
            }
            float peak=0;
            foreach(var meter in meters)
            {
                if(((delegate* unmanaged[Stdcall]<nint,out float,int>)Slot(meter,3))(meter,out float value)<0)
                {
                    Release();
                    retry=0;
                    break;
                }
                if(float.IsFinite(value))
                    peak=Math.Max(peak,value);
            }
            return Math.Min(peak,1);
        }
        catch(COMException){Release();}
        return 0;
    }
    public Vector2 Sample(float dt,Vector2 previous)=>SamplePeak(Peak(),dt,previous);
    internal Vector2 SamplePeak(float peak,float dt,Vector2 previous)
    {
        env=Math.Max(.05f,env+(peak-env)*(1-MathF.Exp(-dt*(peak>env?6f:.45f))));
        float norm=peak<.004f?0:Math.Clamp(peak/env,0,1);
        slowAvg+=(norm-slowAvg)*(1-MathF.Exp(-dt*3.2f));
        float rawBeat=Math.Clamp((norm-slowAvg-.07f)*4.2f,0,1);
        float level=previous.X+(norm-previous.X)*(1-MathF.Exp(-dt*(norm>previous.X?14f:4.5f)));
        return new(level,Math.Max(rawBeat,previous.Y*MathF.Exp(-dt*12f)));
    }
    void Release()
    {
        foreach(var meter in meters)Marshal.Release(meter);
        meters.Clear();
    }
    public void Dispose()
    {
        if(disposed)return;
        disposed=true;
        Release();
        if(initialized)CoUninitialize();
    }
}
