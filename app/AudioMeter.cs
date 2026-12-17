using System.Numerics;
using NAudio.CoreAudioApi;
using NAudio.Wave;

sealed class AudioMeter : IDisposable
{
    const int N=2048, Hop=512;
    readonly float[] ring=new float[N];
    readonly Complex[] fft=new Complex[N];
    readonly double[] previous=new double[N/2+1];
    readonly double[] window=Enumerable.Range(0,N).Select(i=>.5-.5*Math.Cos(Math.Tau*i/(N-1))).ToArray();
    double[] history=[];
    int rate,pos,pending,count,head,untilEstimate,cooldown,kicks,quiet;
    float tempo=116,candidate;
    int confirmations;
    sealed record Reading(float Energy,float Tempo,int Kicks);
    volatile Reading latest=new(0,116,0);
    readonly CancellationTokenSource stop=new();
    readonly Task? worker;

    public AudioMeter(bool live=false)
    {
        if(live) worker=Task.Run(Capture);
    }

    void Capture()
    {
        while(!stop.IsCancellationRequested)
        {
            try
            {
                using var devices=new MMDeviceEnumerator();
                using var device=devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
                string id=device.ID;
                using var input=new WasapiLoopbackCapture(device);
                var format=input.WaveFormat;
                if(format.Encoding!=WaveFormatEncoding.IeeeFloat || format.BitsPerSample!=32)
                    throw new NotSupportedException();
                rate=0;
                int ended=0;
                long lastPacket=Environment.TickCount64;
                input.RecordingStopped+=(_,_)=>Interlocked.Exchange(ref ended,1);
                input.DataAvailable+=(_,e)=>{
                    try
                    {
                        long now=Environment.TickCount64;
                        if(now-lastPacket>700) rate=0;
                        lastPacket=now;
                        var data=System.Runtime.InteropServices.MemoryMarshal.Cast<byte,float>(e.Buffer.AsSpan(0,e.BytesRecorded));
                        int channels=format.Channels, frames=data.Length/channels;
                        for(int i=0;i<frames;i++)
                        {
                            float sum=0;
                            for(int c=0;c<channels;c++) sum+=data[i*channels+c];
                            data[i]=sum/channels;
                        }
                        ProcessMonoSamples(data[..frames],format.SampleRate);
                    }
                    catch { Interlocked.Exchange(ref ended,1); }
                };
                input.StartRecording();
                while(!stop.Token.WaitHandle.WaitOne(800) && Volatile.Read(ref ended)==0)
                {
                    using var current=devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
                    if(current.ID!=id) break;
                }
                input.StopRecording();
            }
            catch { stop.Token.WaitHandle.WaitOne(800); }
        }
    }

    int disposed;
    public void Dispose()
    {
        if(Interlocked.Exchange(ref disposed,1)!=0) return;
        stop.Cancel();
        if(worker==null) stop.Dispose();
        else _=worker.ContinueWith(_=>stop.Dispose(),TaskScheduler.Default);
    }

    // Single producer. Sample reads immutable snapshots without waiting for an FFT.
    public void ProcessMonoSamples(ReadOnlySpan<float> samples,int sampleRate)
    {
        if(sampleRate<8000) return;
        if(rate!=sampleRate)
        {
            rate=sampleRate;
            history=new double[(int)Math.Ceiling(6.5*rate/Hop)];
            pos=pending=head=count=untilEstimate=cooldown=quiet=0;
            Array.Clear(ring);
            Array.Clear(previous);
            confirmations=0;
            tempo=116;
        }
        foreach(float x in samples)
        {
            ring[pos]=float.IsFinite(x)?x:0;
            pos=(pos+1)%N;
            if(++pending<Hop) continue;
            pending=0;
            Analyze();
        }
    }

    double Recent(int age)=>history[(head+history.Length-1-age)%history.Length];

    void Analyze()
    {
        double power=0,hz=(double)rate/Hop;
        for(int i=0;i<N;i++)
        {
            double x=ring[(pos+i)%N];
            power+=x*x;
            fft[i]=x*window[i];
        }
        FftSharp.FFT.Forward(fft);
        double flux=0,bass=0,rms=Math.Sqrt(power/N);
        for(int k=(40*N+rate-1)/rate;k<=150*N/rate;k++)
        {
            double mag=fft[k].Magnitude*4/N;
            flux+=Math.Max(0,mag-previous[k]);
            previous[k]=mag;
            bass+=mag*mag;
        }
        bass=Math.Sqrt(bass);
        if(rms<.002 || bass<.003) flux=0;
        int n=Math.Min(count,(int)hz);
        double mean=0,squares=0;
        for(int i=0;i<n;i++)
        {
            double f=Recent(i);
            mean+=f;
            squares+=f*f;
        }
        mean/=Math.Max(n,1);
        double threshold=mean+1.6*Math.Sqrt(Math.Max(0,squares/Math.Max(n,1)-mean*mean));
        if(--cooldown<=0 && flux>Math.Max(.001,threshold))
        {
            kicks++;
            cooldown=(int)(hz*.29);
        }
        history[head]=flux;
        head=(head+1)%history.Length;
        count=Math.Min(count+1,history.Length);
        if(rms<.002)
        {
            if(++quiet>hz*.7) count=0;
        }
        else
        {
            quiet=0;
            if(--untilEstimate<=0 && count>=hz*2)
            {
                untilEstimate=(int)(hz*.4);
                Estimate(hz);
            }
        }
        latest=new(rms<.002?0:(float)Math.Min(1,Math.Sqrt(4*rms+2*bass)),tempo,kicks);
    }

    void Estimate(double hz)
    {
        double best=.28;
        float winner=0;
        for(int lag=(int)Math.Ceiling(hz*.4);lag<=hz*.8;lag++)
        {
            double cross=0,a=0,b=0;
            for(int i=lag;i<count;i++)
            {
                double x=Recent(i),y=Recent(i-lag);
                cross+=x*y;
                a+=x*x;
                b+=y*y;
            }
            double bpm=60*hz/lag;
            // Repeated fast subdivisions correlate at their in-band multiples.
            double score=cross/Math.Sqrt(a*b+1e-14);
            if(bpm<90 || bpm>140) score*=.91;
            if(score<=best) continue;
            best=score;
            winner=(float)bpm;
        }
        // Require sustained evidence before a large tempo change.
        if(winner==0) { confirmations=0; return; }
        if(Math.Abs(candidate-winner)>4) confirmations=0;
        candidate=winner;
        if(Math.Abs(tempo-winner)<10 || ++confirmations>=6)
        {
            tempo=winner;
            confirmations=0;
        }
    }

    Reading? seen;
    float silence=1,target,correction;
    int lastKick;
    public float Level {get;private set;}
    public float Pulse {get;private set;}
    public float Phase {get;private set;}
    public float Bpm {get;private set;}=116;

    public Vector2 Sample(float dt)
    {
        var data=latest;
        silence+=dt;
        if(!ReferenceEquals(data,seen) && data.Energy>0)
        {
            silence=0;
            target=data.Energy;
        }
        seen=data;
        Level+=((silence>.7f?0:target)-Level)*(1-MathF.Exp(-dt*8));
        if(Level<.001f) Level=0;
        Bpm+=(data.Tempo-Bpm)*(1-MathF.Exp(-dt*3));
        Pulse*=MathF.Exp(-dt*11);
        if(lastKick!=data.Kicks)
        {
            lastKick=data.Kicks;
            Pulse=1;
            correction=Math.Clamp((MathF.Round(Phase)-Phase)*.42f,-.12f,.12f);
        }
        float step=correction*(1-MathF.Exp(-dt*5));
        correction-=step;
        Phase=(Phase+dt*Bpm/60+step)%2;
        return new(Level,Pulse);
    }
}
