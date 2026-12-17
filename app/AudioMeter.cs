using System.Numerics;
using System.Runtime.InteropServices;

sealed unsafe class AudioMeter : IDisposable
{
    [DllImport("ole32")] static extern int CoCreateInstance(in Guid cls,nint outer,int context,in Guid iid,out nint result);
    [DllImport("ole32")] static extern int CoInitializeEx(nint reserved,int flags);
    [DllImport("ole32")] static extern void CoUninitialize();
    readonly bool initialized=CoInitializeEx(0,2)>=0;
    nint meter;
    long retry;
    float fastAvg;
    static nint Slot(nint obj,int index)=>(*(nint**)obj)[index];
    void Connect()
    {
        nint enumerator=0,device=0;
        try
        {
            if(CoCreateInstance(new("BCDE0395-E52F-467C-8E3D-C4579291692E"),0,23,
                new("A95664D2-9614-4F35-A746-DE8DB63617E6"),out enumerator)<0)return;
            if(((delegate* unmanaged[Stdcall]<nint,int,int,out nint,int>)Slot(enumerator,4))(enumerator,0,0,out device)<0)return;
            Guid iid=new("C02216F6-8C67-4B5B-9D00-D008E73E0064");
            if(((delegate* unmanaged[Stdcall]<nint,Guid*,int,nint,out nint,int>)Slot(device,3))(device,&iid,23,0,out var next)>=0)
            {
                Release();
                meter=next;
            }
        }
        finally
        {
            if(device!=0)Marshal.Release(device);
            if(enumerator!=0)Marshal.Release(enumerator);
        }
    }
    public float Peak()
    {
        try
        {
            long now=Environment.TickCount64;
            if(now>=retry){retry=now+5000;Connect();}
            if(meter!=0)
            {
                if(((delegate* unmanaged[Stdcall]<nint,out float,int>)Slot(meter,3))(meter,out float value)>=0 && float.IsFinite(value))
                    return Math.Clamp(value,0,1);
                Release();
            }
        }
        catch(COMException){Release();}
        return 0;
    }
    public Vector2 Sample(float dt,Vector2 previous)
    {
        float peak=Peak(),musicBeat=Math.Max(0,peak-fastAvg);
        fastAvg+=(peak-fastAvg)*(1-MathF.Exp(-dt*12));
        float musicLevel=previous.X+(peak-previous.X)*(1-MathF.Exp(-dt*(peak>previous.X?18:5)));
        return new(musicLevel,Math.Max(musicBeat,previous.Y*MathF.Exp(-dt*14)));
    }
    void Release(){if(meter!=0)Marshal.Release(meter);meter=0;}
    public void Dispose(){Release();if(initialized)CoUninitialize();}
}
