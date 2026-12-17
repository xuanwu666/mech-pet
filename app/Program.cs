using System.Drawing.Imaging;
using System.Numerics;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        bool smoke=args.Contains("--smoke-test");
        try
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            using var renderer=new Renderer();
            if(smoke) Smoke(renderer);
            else Application.Run(new PetWindow(renderer));
            return 0;
        }
        catch(Exception e)
        {
            if(smoke) File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"error.log"),e.ToString());
            else MessageBox.Show(e.Message,"MechPet");
            return 1;
        }
    }
    static unsafe void CheckedRender(Renderer renderer,Pose pose,int n,nint pixels,int stride)
    {
        renderer.Render(pose,n,pixels,stride);
        if(renderer.Extent!=Scene.FixedExtent) throw new InvalidDataException("Projection changed");
        for(int y=0;y<n;y++)
        {
            uint* row=(uint*)(pixels+y*stride);
            if((row[0]|row[n-1])!=0) throw new InvalidDataException($"Side clip {pose.Time}");
            if(y==0||y==n-1)
                for(int x=0;x<n;x++)
                    if(row[x]!=0) throw new InvalidDataException($"Vertical clip {pose.Time}");
        }
    }
    static void CheckMusic(Renderer renderer)
    {
        CheckMusic(renderer,false);
        CheckMusic(renderer,true);
        // Reproduce a beat envelope that never drops below the old lockout threshold.
        Motion held=new(19){Follow=false,Flight=new(),Roam=false,Music=new(.8f,.6f)};
        Motion idle=new(19){Follow=false,Flight=new(),Roam=false};
        int reversals=0,side=0;
        for(int i=1;i<=180;i++)
        {
            float t=i/60f;
            float drift=held.Step(t,default,default,330,false).Drift-idle.Step(t,default,default,330,false).Drift;
            if(MathF.Abs(drift)<.1f||Math.Sign(drift)==side)continue;
            if(side!=0)reversals++;
            side=Math.Sign(drift);
        }
        if(reversals<6)throw new InvalidDataException($"Held beat reversals {reversals}");
    }
    static unsafe void CheckMusic(Renderer renderer,bool pop)
    {
        using var meter=new AudioMeter();
        const float dt=1f/60;
        Vector2 signal=default;
        for(int i=0;i<60;i++)
        {
            signal=meter.SamplePeak(.001f,dt,signal);
            if(signal!=default)throw new InvalidDataException("Noise gate");
        }
        Motion dance=new(19){Follow=false,Flight=new(),Roam=false,ShowWings=true};
        Motion idle=new(19){Follow=false,Flight=new(),Roam=false};
        var frames=new Pose[180];
        int beats=0;
        float minBob=float.MaxValue,maxBob=float.MinValue;
        float lastLift=0,lastDrift=0,minDrift=0,maxDrift=0;
        bool rising=false;
        Vector3 low=new(float.MaxValue),high=new(float.MinValue);
        for(int i=0;i<frames.Length;i++)
        {
            float t=(i+1)*dt;
            int phase=i%30;
            float peak=pop ? .06f+.09f*MathF.Exp(-phase*.17f)+.012f*MathF.Abs(MathF.Sin(phase*.8f))
                           : phase<6?.10f:.04f;
            signal=meter.SamplePeak(peak,dt,signal);
            dance.Music=signal;
            var p=frames[i]=dance.Step(t,default,default,330,false);
            var q=idle.Step(t,default,default,330,false);
            if(p.WingOpen!=0)throw new InvalidDataException($"Dance wings {i} {p.WingOpen}");
            if(i>0)
            {
                var prev=frames[i-1];
                Vector3 step=Vector3.Abs(new(p.Bob-prev.Bob,p.Roll-prev.Roll,p.Pitch-prev.Pitch));
                if(!(step.X<.09f&&step.Y<2.2f&&step.Z<2.2f))
                    throw new InvalidDataException($"Dance step {i} {step}");
            }
            float lift=p.Bob-q.Bob,drift=p.Drift-q.Drift;
            if(lift-lastLift>.01f&&!rising){beats++;rising=true;}
            if(lift<lastLift)rising=false;
            if(MathF.Abs(drift-lastDrift)>=.07f||i>0&&MathF.Abs(p.Drift-frames[i-1].Drift)>=.09f)throw new InvalidDataException($"Drift step {i}");
            minBob=Math.Min(minBob,p.Bob);
            maxBob=Math.Max(maxBob,p.Bob);
            lastLift=lift;
            lastDrift=drift;
            minDrift=Math.Min(minDrift,drift);
            maxDrift=Math.Max(maxDrift,drift);
            if(!pop&&i>=60&&(phase==0&&(signal.X<=.5f||signal.Y<=.35f)||phase==29&&signal.Y>=.1f))
                throw new InvalidDataException($"Quiet beat {i} {signal}");
            Vector3 delta=new(p.Bob-q.Bob,p.Roll-q.Roll,p.Pitch-q.Pitch);
            low=Vector3.Min(low,delta);
            high=Vector3.Max(high,delta);
        }
        if(maxBob-minBob<.55f||beats<5||minDrift>=-.2f||maxDrift<=.2f||high.X-low.X<.55f||low.Y>=-6||high.Y<=6||high.Z-low.Z<.6f)
            throw new InvalidDataException($"Dance pop={pop} beats={beats} drift={minDrift}/{maxDrift} range {low} {high}");
        foreach(int size in new[]{260,330,420})
        {
            var pixels=new uint[size*size];
            fixed(uint* ptr=pixels)
                foreach(var p in frames)CheckedRender(renderer,p,size,(nint)ptr,size*4);
        }
        dance.Step(95,default,default,330,false);
        if(dance.State==4||dance.Fps!=60)throw new InvalidDataException("Music sleep or FPS");
        for(int i=1;i<=180;i++)
        {
            dance.Music=meter.SamplePeak(.001f,dt,dance.Music);
            dance.Step(95+i*dt,default,default,330,false);
        }
        if(dance.State!=4||dance.Music.Length()>.001f)throw new InvalidDataException("Music release");
    }
    static unsafe void CheckMotion(Renderer renderer)
    {
        CheckMusic(renderer);
        using var meter=new AudioMeter();
        if(!(meter.Peak() is >=0 and <=1))throw new InvalidDataException("Audio");
        Motion idle=new(19){AutoSleep=false,Follow=false};
        Motion folded=new(19){AutoSleep=false,Follow=false,ShowWings=false};
        int modes=0,changes=0,blinks=0;
        Pose prior=default;
        Vector2 speed=default;
        float maxWing=0;
        for(int j=1;j<=48000;j++)
        {
            var p=idle.Step(j*.005f,default,default,260,false);
            if(folded.Step(j*.005f,default,default,330,false).WingOpen!=0 || folded.Wing!=0)
                throw new InvalidDataException("Disabled idle wings");
            modes|=1<<idle.Mode;
            if(idle.Mode==1)maxWing=Math.Max(maxWing,p.WingOpen);
            var v=new Vector2(p.Drift-prior.Drift,p.Bob-prior.Bob)*200;
            if(j>2&&(v.Length()>6||(v-speed).Length()>.25f))throw new InvalidDataException($"Path discontinuity {j} {v} {speed}");
            if(p.Mood!=prior.Mood)
            {
                changes++;
                if(p.Blink<.95f)throw new InvalidDataException("Transition");
            }
            if(p.Blink>0&&prior.Blink==0)blinks++;
            speed=v;
            prior=p;
        }
        if(modes!=31||maxWing<.99f||changes<20||blinks<30)throw new InvalidDataException("Idle coverage");
        for(int i=0;i<12;i++)
        {
            int side=i<10?0:i==10?-1:1;
            Motion sample=new(19){Selected=i<10?i:0,Roam=false,Follow=false,Flight=new(){Side=side,Lean=-side}};
            Pose face=default;
            for(int j=1;j<=120;j++)face=sample.Step(j/60f,default,default,260,false);
            if(face.Mood!=Math.Min(i,10)||face.Blink!=0||face.PeekSide!=side||
               side!=0&&face.Gaze.X!=-.18f*side)throw new InvalidDataException($"Face selection {i}");
            foreach(int size in new[]{260,330,420})
            {
                var pixels=new uint[size*size];
                fixed(uint* ptr=pixels)CheckedRender(renderer,face,size,(nint)ptr,size*4);
            }
        }
        Motion sleep=new();
        sleep.Touch(1);
        for(int j=1;j<=336;j++)
        {
            sleep.Step(1+j/60f,default,default,260,false);
            if(j>=60&&j<216&&sleep.Energy>.012f||j==246&&sleep.Energy is <.4f or >.47f||
                j==336&&sleep.Energy is <.87f or >.92f)throw new InvalidDataException($"Calm {j} {sleep.Energy}");
        }
        sleep.Step(90.99f,default,default,260,false);
        if(sleep.State==4)throw new InvalidDataException("Early sleep");
        sleep.Step(91,default,default,260,false);
        if(sleep.State!=4||sleep.Step(92,default,default,260,false).Yawn<.99f||
           sleep.Step(93,default,default,260,false).Yawn!=0)throw new InvalidDataException("Sleep");
        Rectangle bounds=new(0,0,1000,800);
        foreach(var direction in new Point[]{new(1,0),new(-1,0),new(0,1),new(0,-1)})
        {
            Flight flight=new(){Peek=false};
            Point end=new(400+direction.X*450,293+direction.Y*339);
            flight.Track(0,new(end.X-direction.X*90,end.Y-direction.Y*90));
            flight.Release(.06f,end,new(500,400),bounds,200);
            flight.Move(.08f,.02f,bounds,200,default,false,false,idle);
            if(Vector2.Dot(flight.Velocity,new(direction.X,direction.Y))>=0||flight.Impulse==default)
                throw new InvalidDataException("Bounce");
        }
        Ribbon calm=new(),pull=new();
        for(int j=0;j<=360;j++)
        {
            Pose p=new(Time:j/60f);
            calm.Update(p,Matrix4x4.Identity);
            pull.Update(p with {DragVelocity=new(j<180?12:14,0)},Matrix4x4.Identity);
            if(calm.ApexHeight is <2.87f or >3.03f||Math.Abs(pull.ApexHeight-calm.ApexHeight)>.001f||
               Math.Abs(pull.ApexOffset.X)>.001f)throw new InvalidDataException("Arch drag");
            // The shell ends at Z=-3.16007 and both ear shells fit within |X|=3.40649.
            for(int i=7*8*6;i<27*8*6;i++)
            {
                var v=pull.Data[i].Position;
                if(Math.Abs(v.X)<3.42f&&v.Z> -3.18f)throw new InvalidDataException($"Arch clearance {j} {i} {v}");
            }
        }
        float peak=0;
        for(int j=1;j<=60;j++)
        {
            pull.Update(new(Time:6+j/60f,Impulse:j==1?new(2300,0):default),Matrix4x4.Identity);
            peak=Math.Max(peak,-pull.ApexOffset.X);
            if(pull.ApexOffset.Length()>.851f)throw new InvalidDataException("Impulse limit");
        }
        if(peak<.5f)throw new InvalidDataException("Missing impulse");
        foreach(int size in new[]{260,330,420,390,520})
        foreach(int mode in new[]{0,1,2}) // Flight, horizontal drag, upward drag
        {
            Flight glide=new(){Airborne=mode==0};
            Motion drop=new(18){Roam=false,Flight=glide};
            Motion disabled=new(18){Roam=false,Flight=glide};
            for(int j=0;j<=80;j++)
            {
                int elapsed=Math.Max(0,j-11);
                Point pt=new(4*elapsed,4*Math.Min(j,11)-(mode==2?4*elapsed:0));
                glide.Velocity.Y=j>0&&j<=11?100:0;
                var w=drop.Step(1+j/60f,pt,pt,size,mode!=0).WingOpen;
                if(j==6) disabled.ShowWings=false;
                var hidden=disabled.Step(1+j/60f,pt,pt,size,mode!=0);
                if(j>=6 && (hidden.WingOpen!=0 || disabled.Wing!=0))
                    throw new InvalidDataException($"Disabled wings {size}/{mode} frame {j}");
                // 12 frames fit inside 210 ms. Frame 13 starts closing.
                if(w is <0 or >1 || j==11 && (w<.94f||w>.974f) ||
                   elapsed==12 && w<.998f || elapsed==13 && (w<.97f||w>.99f) ||
                   elapsed==32 && (w<.05f||w>.06f) || j==80 && w!=0)
                    throw new InvalidDataException($"Glide {size}/{mode} frame {j}: {w}");
            }
        }
        Flight desktop=new();
        Motion edge=new(19){Roam=false,Flight=desktop};
        int index=0;
        Point near=new(12,300);
        desktop.Reset(near);
        PetWindow.ClickPet(desktop,edge,0,ref index);
        if(desktop.Move(.01f,.01f,bounds,200,default,false,false,edge)!=near||desktop.Side!=0||index!=1)
            throw new InvalidDataException("Edge click");
        desktop.BeginDrag(new(80,300),.02f);
        desktop.Release(.08f,near,new(12,400),bounds,200);
        Point position=default;
        for(int j=1;j<=300;j++)
        {
            position=desktop.Move(.08f+j/60f,1/60f,bounds,200,j<18?new(500,400):new(70,400),false,false,edge);
            if(desktop.Side!=-1)throw new InvalidDataException("Peek linger");
        }
        if(position.X!=-92)throw new InvalidDataException("Peek position");
        desktop.Move(5.1f,.02f,bounds,200,new(200,400),false,false,edge);
        for(int j=1;j<=60;j++)position=desktop.Move(5.1f+j/60f,1/60f,bounds,200,new(70,400),false,false,edge);
        if(position!=new Point(58,264)||desktop.Side!=0)throw new InvalidDataException("Return");
        Flight away=new();
        away.BeginDrag(new(0,300),0);
        away.Release(.05f,new(35,300),new(135,400),bounds,200);
        if(!away.Airborne||away.Side!=0)throw new InvalidDataException("Throw away from edge");
        foreach(int side in new[]{-1,1})
        foreach(int gap in new[]{0,16,17,40})
        {
            Flight placement=new();
            Point mouse=new(side<0?gap:999-gap,400);
            Point origin=new(mouse.X-100,300);
            placement.BeginDrag(origin,0);
            placement.Release(.2f,origin,mouse,bounds,200);
            int expected=gap<=16?side:0;
            for(int j=0;j<=150;j++)
            {
                if(placement.Side!=expected)throw new InvalidDataException($"Placement {side}/{gap}");
                placement.Move(.2f+j/60f,1/60f,bounds,200,mouse,false,false,edge);
            }
        }
        Flight landing=new();
        landing.BeginDrag(new(42,500),0);
        landing.Release(.05f,new(41,530),new(141,630),bounds,200);
        for(int j=1;j<=600&&landing.Airborne;j++)
            landing.Move(.05f+j/120f,1/120f,bounds,200,new(50,700),false,false,edge);
        if(landing.Side!=0)throw new InvalidDataException("Landing near edge");
        // At size 200 the window reaches the right edge at 800 and the body at 860.
        foreach(bool peek in new[]{false,true})
        {
            Flight right=new(){Peek=peek};
            right.Reset(new(799,300));
            right.Airborne=true;
            right.Velocity=new(360,0);
            for(int j=1;j<=60;j++)
            {
                Point p=right.Move(j/360f,1/360f,bounds,200,default,false,false,idle);
                if(j==1&&p.X!=800)throw new InvalidDataException("Window edge");
                if(right.Side!=0||right.Velocity.X<=0||!right.Airborne||right.Impulse!=default)
                    throw new InvalidDataException($"Early contact {peek}/{p}");
            }
            for(int j=61;j<=80&&right.Side==0&&right.Velocity.X>0;j++)
                right.Move(j/360f,1/360f,bounds,200,default,false,false,idle);
            if(right.Position.X!=860||(peek ? right.Side!=1||right.Airborne
                : right.Side!=0||!right.Airborne||right.Velocity.X>=0||right.Impulse.X>=0))
                throw new InvalidDataException($"Visual edge {peek}/{right.Position}");
        }
        foreach(int speedX in new[]{700,2800})
        foreach(int side in new[]{-1,1})
        foreach(bool peek in new[]{true,false})
        {
            Flight toss=new(){Peek=peek};
            int x=side<0?5:795;
            toss.BeginDrag(new(x-side*speedX/20,300),0);
            toss.Release(.05f,new(x,300),new(x+100,400),bounds,200);
            if(!toss.Airborne)throw new InvalidDataException("Launch");
            for(int j=1;j<=15;j++)toss.Move(.05f+j/120f,1/120f,bounds,200,new(985,400),false,false,edge);
            if(peek)
            {
                if(toss.Side!=side||toss.Airborne)throw new InvalidDataException("Catch");
                PetWindow.ClickPet(toss,edge,.2f,ref index);
                if(toss.Side!=0)throw new InvalidDataException("Peek click");
            }
            else if(toss.Side!=0||!toss.Airborne||side*toss.Velocity.X>=0)throw new InvalidDataException("Hard bounce");
        }
        Point frozen=position;
        if(desktop.Move(2.1f,.05f,bounds,200,new(800,500),true,true,idle)!=frozen)
            throw new InvalidDataException("Pause");
        for(int j=121;j<=240;j++)position=desktop.Move(j/60f,1/60f,bounds,200,new(800,500),true,false,idle);
        if(Math.Abs(position.X-700)+Math.Abs(position.Y-400)>3)throw new InvalidDataException("Chase");
        foreach(Point corner in new Point[]{new(0,0),new(999,799)})
        {
            for(int j=1;j<=180;j++)position=desktop.Move(4+j/60f,1/60f,bounds,200,corner,true,false,idle);
            if(position!=(corner.X==0?new Point(-60,-56):new Point(860,642)))
                throw new InvalidDataException($"Chase corner {position}");
        }
        Motion motion=new(27){ShowClock=true};
        int frame=0;
        foreach(int n in new[]{260,330,420})
        {
            var pixels=new uint[n*n];
            fixed(uint* data=pixels)
            for(int j=0;j<180;j++)
            {
                frame++;
                bool drag=j>=75;
                var mouse=drag?new Point((j/5%2==0?1:-1)*n,n):new Point(0,0);
                var pose=motion.Step((frame+1)/20f,mouse,mouse,n,drag);
                if(j>=100)pose=pose with {Roll=(j%9-4)*8,Pitch=j%2==0?36:-12,Yaw=(j%5-2)*18,
                    ShowRibbon=true,ShowGoggles=true,WingOpen=1,Thrust=2,Music=Vector2.One,Bob=j%4<2?1.55f:-1,Drift=j%3-1,Dash=1};
                CheckedRender(renderer,pose,n,(nint)data,n*4);
                for(int k=0;k<n*2;k++)
                    if((data[k]|data[n*n-1-k]|data[k/2*n+k%2]|data[(k/2+1)*n-1-k%2])!=0)
                        throw new InvalidDataException($"Clip {n} {j}");
            }
        }
    }
    // Sample the frontal visor at 1200 px, excluding the shell and ribbon.
    static unsafe void CheckVisor(Renderer renderer,int n,HashSet<int> eyes,HashSet<int> mouths,Pose pose)
    {
        var pixels=new uint[n*n];
        int Green(int x,int y)=>(int)(pixels[y*n+x]>>8)&255;
        int Shape(int left,int right,int top,int bottom)
        {
            HashCode hash=new();
            int lit=0;
            for(int y=top;y<bottom;y++)
            for(int x=left;x<right;x++)
            {
                bool on=Green(x,y)>140;
                if(on)lit++;
                hash.Add(on);
            }
            if(lit<40)throw new InvalidDataException($"Missing feature {pose.Mood}/{top}");
            return hash.ToHashCode();
        }
        void Draw(float gaze,float blink)
        {
            var front=pose with {Yaw=0,Roll=0,Gaze=new(gaze,0),Blink=blink};
            fixed(uint* ptr=pixels)CheckedRender(renderer,front,n,(nint)ptr,n*4);
        }
        Draw(pose.Gaze.X,0);
        if(!eyes.Add(Shape(496,704,693,750))||!mouths.Add(Shape(564,636,753,782)))
            throw new InvalidDataException($"Duplicate feature {pose.Mood}/{pose.PeekSide}");
        foreach(float gaze in new[]{-.18f,.18f})
        foreach(float blink in new[]{0f,1f})
        {
            Draw(gaze,blink);
            // Span both the visor midline and the old gaze-relative seam.
            // Follow the lower lip for the circular mouth.
            int last=0;
            // Short mouths end before the old seam. Stay inside their rounded caps.
            int reach=blink==0 && pose.Mood is 2 or 4?5:13;
            for(int x=600-reach;x<600+reach;x++)
            {
                int bottom=0;
                for(int y=753;y<782;y++)if(Green(x,y)>140)bottom=y;
                if(bottom==0 || last!=0&&Math.Abs(bottom-last)>2)
                    throw new InvalidDataException($"Mouth seam {pose.Mood}/{gaze}/{blink} at {x}: {last} to {bottom}");
                last=bottom;
            }
        }
    }

    static void Expressions(Renderer renderer,string dir)
    {
        const int n=1200,w=600,h=500;
        string[] names=["0   Default","1   Happy","2   Shock","3   Dizzy","4   Sleep","5   Curious",
            "6   Smug","7   Sparkle","8   Dash","9   Drowsy","Left-edge peek","Right-edge peek"];
        using var sheet=new Bitmap(4*w,3*h);
        using var tile=new Bitmap(n,n,PixelFormat.Format32bppPArgb);
        using var g=Graphics.FromImage(sheet);
        using var font=new Font("Segoe UI",26,FontStyle.Bold,GraphicsUnit.Pixel);
        g.Clear(Color.FromArgb(13,23,39));
        using var bg=new SolidBrush(Color.FromArgb(28,44,66));
        HashSet<int> eyes=new(),mouths=new();
        for(int i=0;i<12;i++)
        {
            int side=i<10?0:i==10?-1:1;
            Pose pose=new(-24*side,0,12*side,Time:1,Mood:Math.Min(i,10),PeekSide:side,Gaze:new(-.18f*side,0));
            CheckVisor(renderer,n,eyes,mouths,pose);
            int x=i%4*w,y=i/4*h;
            var data=tile.LockBits(new(0,0,n,n),ImageLockMode.ReadWrite,tile.PixelFormat);
            try{CheckedRender(renderer,pose,n,data.Scan0,data.Stride);}
            finally{tile.UnlockBits(data);}
            g.FillRectangle(bg,x+3,y+3,w-6,h-6);
            g.DrawImage(tile,new Rectangle(x+4,y+4,w-8,h-66),new Rectangle(304,432,w-8,h-66),GraphicsUnit.Pixel);
            g.DrawString(names[i],font,Brushes.LightCyan,x+26,y+h-50);
        }
        sheet.Save(Path.Combine(dir,"expressions_v2.png"),ImageFormat.Png);
    }

    static unsafe void Goggles(Renderer renderer)
    {
        Motion motion=new(27);
        if(motion.ShowRibbon || motion.Step(.5f,default,default,330,false).ShowRibbon)
            throw new InvalidDataException("Ribbon default");
        motion.ShowRibbon=true;
        var enabled=motion.Step(.75f,default,default,330,false);
        if(!enabled.ShowRibbon)throw new InvalidDataException("Ribbon toggle");
        if(!motion.Step(1,default,default,330,false).ShowGoggles)
            throw new InvalidDataException("Goggles default");
        motion.ShowGoggles=false;
        if(motion.Step(2,default,default,330,false).ShowGoggles)
            throw new InvalidDataException("Goggles toggle");
        const int n=1200;
        const int panel=800;
        using var sheet=new Bitmap(panel*2,panel*2);
        using var g=Graphics.FromImage(sheet);
        g.Clear(Color.FromArgb(26,39,62));
        using var dark=new SolidBrush(Color.FromArgb(20,31,51));
        g.FillRectangle(dark,panel,0,panel,panel);
        g.FillRectangle(dark,0,panel,panel,panel);
        g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        using var label=new Font("Segoe UI",19,FontStyle.Bold,GraphicsUnit.Pixel);
        using var caption=new SolidBrush(Color.FromArgb(180,209,231));
        g.DrawString("DEFAULT",label,caption,32,28);
        g.DrawString("HOVER",label,caption,panel+32,28);
        g.DrawString("36 DEG   /   LEFT + RIGHT",label,caption,32,panel+28);
        g.DrawString("330 PX   /   1:1",label,caption,panel+32,panel+28);
        Motion hover=new(27);
        float previous=0;
        for(int frame=1;frame<=270;frame++)
        {
            float alpha=hover.Step(frame/60f,frame<=144?default:new Point(200,0),default,330,false).HudAlpha;
            if((frame<60 && alpha!=0) || (frame==84 && (alpha<.55f || alpha>.65f)) ||
               (frame==144 && (alpha<.94f || alpha>.97f)) || (frame==270 && alpha!=0) ||
               (frame<=144 ? alpha<previous : alpha>previous))
                throw new InvalidDataException($"HUD fade {frame}: {alpha}");
            previous=alpha;
        }

        Pose idle=new(Time:1,ShowRibbon:false);
        Pose[] poses=[idle,idle with {HudAlpha=1},idle with {Yaw=-36},idle with {Yaw=36},
            enabled,idle with {ShowGoggles=false},idle with {Yaw=-22},idle with {Yaw=22}];

        void CheckHud(Pose pose)
        {
            var off=new uint[n*n];
            var on=new uint[n*n];
            fixed(uint* a=off,b=on)
            {
                renderer.Render(pose,n,(nint)a,n*4,4.25f);
                renderer.Render(pose with {HudAlpha=1},n,(nint)b,n*4,4.25f);
            }
            int letters=0,bars=0;
            bool lit=false;
            for(int y=0;y<n;y++)
            for(int x=0;x<n;x++)
            {
                int k=y*n+x;
                if(y==799 && x>=787 && x<=932)
                {
                    bool bright=((on[k]>>8)&255)>180;
                    if(bright&&!lit)bars++;
                    lit=bright;
                }
                if(y>=1100 || off[k]==on[k])continue; // Exclude animated exhaust.
                if(x is >=768 and <=881 && y is >=523 and <=589)letters++;
                else if(x is >=787 and <=932 && y is >=775 and <=824)
                {
                    if(((off[k]>>8)&255)>150 || (off[k]>>24)!=255)
                        throw new InvalidDataException($"Battery overlap {pose.Mood} at {x},{y}");
                }
                else throw new InvalidDataException($"Unexpected HUD at {x},{y}");
            }
            // Center of X and the two lower joints of W.
            foreach(int x in new[]{798,833,853})
            {
                int k=(x==798?556:573)*n+x;
                if(on[k]==off[k] || ((on[k]>>8)&255)<180)
                    throw new InvalidDataException($"Missing insignia stroke at {x}");
            }
            if(letters<4200 || bars!=5)throw new InvalidDataException($"HUD {letters}/{bars}");
        }
        CheckHud(idle);
        for(int mood=0;mood<12;mood++)
        {
            int side=mood<10?0:mood==10?-1:1;
            CheckHud(idle with {Mood=Math.Min(10,mood),Gaze=side==0?new(.18f,.18f):new(-.18f*side,0),
                PeekSide=side,Dash=mood==8?1:0});
        }
        CheckHud(idle with {Blink=1});
        double leftCenter=0;
        var front=new uint[n*n];
        for(int i=0;i<poses.Length;i++)
        {
            using var tile=new Bitmap(n,n,PixelFormat.Format32bppPArgb);
            var bits=tile.LockBits(new(0,0,n,n),ImageLockMode.ReadWrite,tile.PixelFormat);
            try
            {
                if(i==4)
                    for(int j=40;j>0;j--)
                        CheckedRender(renderer,poses[i] with {Time=2-j/60f},n,bits.Scan0,bits.Stride);
                renderer.Render(poses[i],n,bits.Scan0,bits.Stride,i==4?Scene.FixedExtent:i is 2 or 3?9.6f:4.25f);
                var pixels=new ReadOnlySpan<uint>((void*)bits.Scan0,n*n);
                if(i==0)pixels.CopyTo(front);
                if(i==4)
                {
                    var bare=new uint[n*n];
                    fixed(uint* ptr=bare)
                        renderer.Render(enabled with {ShowRibbon=false},n,(nint)ptr,n*4);
                    int silk=0;
                    for(int k=0;k<n*n;k++)if(bare[k]!=pixels[k])silk++;
                    if(silk<1000)throw new InvalidDataException($"Ribbon pixels {silk}");
                }
                if(i>=6)
                {
                    // Mirror the near lens into the same coordinates to cancel head motion.
                    int count=0,sum=0;
                    for(int y=470;y<514;y++)
                    for(int x=515;x<685;x++)
                    {
                        uint c=pixels[y*n+(i==6?n-1-x:x)];
                        if(((c>>16)&255)>175 && ((c>>8)&255)>225 && (c&255)>240)
                        {
                            count++;
                            sum+=x;
                        }
                    }
                    if(count<400)throw new InvalidDataException($"Missing lens highlight {count}");
                    double center=(double)sum/count;
                    if(i==6)leftCenter=center;
                    else if(Math.Abs(center-leftCenter)<15)
                        throw new InvalidDataException($"Lens centroid {leftCenter}/{center}");
                }
                if(i==5)
                {
                    // Both glass footprints and the bridge must reveal porcelain.
                    foreach(int x in new[]{412,600,788})
                    for(int y=508;y<=550;y++)
                    {
                        uint c=pixels[y*n+x];
                        if(((c>>16)&255)<215 || ((c>>8)&255)<210 || (c&255)<195)
                            throw new InvalidDataException($"Forehead occluded at {x},{y}");
                    }
                    int left=0,right=0;
                    for(int y=300;y<660;y++)
                    for(int x=340;x<860;x++)
                    {
                        int k=y*n+x;
                        if(front[k]==pixels[k])continue;
                        if(x<n/2)left++;else right++;
                    }
                    if(left<30000||right<30000)throw new InvalidDataException("Goggle on/off diff");
                }
            }
            finally {tile.UnlockBits(bits);}
            if(i<2)g.DrawImage(tile,i*panel,0,panel,panel);
            else if(i<4)g.DrawImage(tile,new Rectangle((i-2)*panel/2,panel,panel/2,panel),
                new Rectangle(300,0,n/2,n),GraphicsUnit.Pixel);
        }
        const int native=330;
        for(int j=0;j<2;j++)
        {
            using var preview=new Bitmap(native,native,PixelFormat.Format32bppPArgb);
            var bits=preview.LockBits(new(0,0,native,native),ImageLockMode.ReadWrite,preview.PixelFormat);
            try { CheckedRender(renderer,poses[j],native,bits.Scan0,bits.Stride); }
            finally { preview.UnlockBits(bits); }
            int x=panel+35+j*400;
            g.DrawImageUnscaled(preview,x,panel+235);
            g.DrawString(j==0?"DEFAULT":"HOVER",label,caption,x+(j==0?122:132),panel+583);
        }
        string dir=Path.GetFullPath("../../../renders",AppContext.BaseDirectory);
        Directory.CreateDirectory(dir);
        sheet.Save(Path.Combine(dir,"goggles_check.png"),ImageFormat.Png);
    }
    static unsafe void Smoke(Renderer renderer)
    {
        Goggles(renderer);
        const int n=800;
        Pose[] poses=[new(Time:1),new(Time:1,DragVelocity:new(14,0)),
            new(0,8,Time:2,WingOpen:1),new(24,0,-12,Time:3,Mood:10,PeekSide:-1,Gaze:new(.18f,0))];
        using var sheet=new Bitmap(n*2,n*2);
        using var tile=new Bitmap(n,n,PixelFormat.Format32bppPArgb);
        using var g=Graphics.FromImage(sheet);
        g.Clear(Color.FromArgb(30,38,55));
        g.FillRectangle(Brushes.WhiteSmoke,0,0,n,n*2);
        for(int i=0;i<4;i++)
        {
            var bits=tile.LockBits(new(0,0,n,n),ImageLockMode.ReadWrite,tile.PixelFormat);
            try
            {
                for(int j=24;j>0;j--)
                    CheckedRender(renderer,poses[i] with {Time=poses[i].Time-j/60f},n,bits.Scan0,bits.Stride);
                CheckedRender(renderer,poses[i],n,bits.Scan0,bits.Stride);
                int solid=0,partial=0;
                for(int y=0;y<n;y++)
                for(int x=0;x<n;x++)
                {
                    byte* p=(byte*)bits.Scan0+y*bits.Stride+x*4;
                    if(p[0]>p[3]+1||p[1]>p[3]+1||p[2]>p[3]+1) throw new InvalidDataException("Alpha");
                    if(p[3]>0&&(x<2||y<2||x>=n-2||y>=n-2)) throw new InvalidDataException($"Clip {i}");
                    if(p[3]==255) solid++;
                    else if(p[3]!=0) partial++;
                }
                if(solid<n*n*.07||partial<n) throw new InvalidDataException($"Coverage {solid} {partial}");
            }
            finally {tile.UnlockBits(bits);}
            var cell=new Rectangle(i%2*n,i/2*n,n,n);
            g.SetClip(cell);
            g.DrawImageUnscaled(tile,cell.X-(i==3?(int)(.46f*n):0),cell.Y);
            g.ResetClip();
            using var label=new Font("Segoe UI",24,FontStyle.Bold);
            string[] labels=["Calm idle","Horizontal drag (14, 0)","Glide","Left-edge peek"];
            g.DrawString(labels[i],label,i%2==0?Brushes.MidnightBlue:Brushes.White,cell.X+32,cell.Y+24);
        }
        PetWindow.CheckMessages(renderer);
        CheckMotion(renderer);

        var dir=Path.GetFullPath("../renders",AppContext.BaseDirectory);
        if(!Directory.Exists(dir)) dir=Path.GetFullPath("../../../renders",AppContext.BaseDirectory);
        Directory.CreateDirectory(dir);
        Expressions(renderer,dir);
        sheet.Save(Path.Combine(dir,"tuning_check_v2.png"),ImageFormat.Png);
        using var gallery=new Bitmap(3*n,2*n);
        using var canvas=Graphics.FromImage(gallery);
        canvas.Clear(Color.FromArgb(20,34,57));
        Pose[] samples=[
            new(Clock:DateTime.Now),
            new(-9,12,6,WingOpen:1,DragVelocity:new(0,-12)),
            new(15,-6,20,Face:Vector4.UnitZ,Mood:3,Thrust:.32f,WingOpen:.42f),
            new(24,12,-15,Mood:8,Thrust:.75f,Dash:1,Gaze:new(.16f,-.08f),WingOpen:.9f,DragVelocity:new(34,-15)),
            new(24,1,-12,Mood:10,PeekSide:-1,Gaze:new(.18f,0)),
            new(-6,4,7,Mood:7,Extra:Vector3.UnitZ,Music:new(.92f,.72f),Thrust:.74f)];
        for(int i=0;i<samples.Length;i++)
        {
            var b=tile.LockBits(new(0,0,n,n),ImageLockMode.ReadWrite,tile.PixelFormat);
            try
            {
                var p=samples[i] with {Time=10+i*2};
                if(i==0)
                {
                    Motion clockOnly=new(27){ShowClock=true,ShowRibbon=false};
                    var clockPose=clockOnly.Step(1,default,default,n,false);
                    Ribbon silk=new();
                    silk.Update(p,Matrix4x4.Identity);
                    silk.Update(clockPose,Matrix4x4.Identity);
                    if(silk.Count!=6 || silk.Data.Take(silk.Count).Any(v=>v.Kind!=10))
                        throw new InvalidDataException("Expected only the clock quad");
                    foreach(var sample in new[]{clockPose,p})
                    {
                        CheckedRender(renderer,sample with {Clock=null},n,b.Scan0,b.Stride);
                        int CountClock()
                        {
                            int count=0;
                            for(int y=0;y<n/4;y++)
                            for(int x=n/3;x<2*n/3;x++)
                                if(*((byte*)b.Scan0+y*b.Stride+x*4+3)>120)count++;
                            return count;
                        }
                        int before=CountClock();
                        CheckedRender(renderer,sample,n,b.Scan0,b.Stride);
                        if(CountClock()-before<900)throw new InvalidDataException("Clock");
                    }
                }
                else
                {
                    for(int j=0;j<=24;j++)
                    {
                        var frame=p with {Time=p.Time+(j-24)/60f};
                        if(i==2)frame=frame with {Roll=j<17?-12:20,Impulse=j==17?new(-2300,400):default,
                            DragVelocity=j<17?new(24,0):new(-19,0)};
                        CheckedRender(renderer,frame,n,b.Scan0,b.Stride);
                    }
                }
            }
            finally{tile.UnlockBits(b);}
            var cell=new Rectangle(i%3*n,i/3*n,n,n);
            canvas.SetClip(cell);
            if(i%2==1)canvas.FillRectangle(Brushes.WhiteSmoke,cell);
            canvas.DrawImageUnscaled(tile,cell.X-(i==4?(int)(.46*n):0),cell.Y);
            canvas.ResetClip();
        }
        gallery.Save(Path.Combine(dir,"xuanwu_showcase.png"),ImageFormat.Png);
    }
}

partial class PetWindow
{
    [System.Runtime.InteropServices.DllImport(User,EntryPoint="SendMessageW")]
    static extern nint SendMouse(nint window,int message,nint buttons,nint coordinates);

    sealed class CaptureProbe(Renderer renderer) : PetWindow(renderer)
    {
        public bool LoseOnUp;
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if(LoseOnUp)Capture=false;
            base.OnMouseUp(e);
        }
    }

    internal static void CheckMessages(Renderer renderer)
    {
        using var pet=new CaptureProbe(renderer);
        var screen=Screen.PrimaryScreen!;
        var r=screen.WorkingArea;
        int mid=r.Left+r.Width/2,y=r.Top+r.Height/2;
        pet.Location=new(mid-130,y-130);
        var hwnd=pet.Handle;
        int n=pet.Width;
        const int down=0x201,move=0x200,up=0x202;
        void Send(int msg,int x)
        {
            pet.CursorOverride=()=>new(x,y);
            var p=pet.PointToClient(new(x,y));
            SendMouse(hwnd,msg,msg==up?0:1,(p.Y<<16)|(0xFFFF&p.X));
            if(msg==down&&(!pet.held||!pet.Capture))throw new InvalidDataException("Mouse down capture");
            if(msg==up&&(pet.held||pet.drag||pet.Capture))throw new InvalidDataException("Mouse up cleanup");
        }
        void Start(int x)
        {
            pet.dragScreen=null;
            pet.flight.Reset(new(x-n/2,y-n/2));
            pet.Location=pet.flight.Position;
            Send(down,x);
        }
        void Tick(float t,int x)=>pet.Advance(t,1/60f,new(x,y),false,false,
            pet.dragScreen??Screen.FromRectangle(new(pet.flight.Position,pet.Size)));
        foreach(int sign in new[]{-1,1})
        {
            int edge=sign<0?r.Left:r.Right;
            int near=edge-sign*(n/2+10);
            Start(near);
            int clicksBefore=pet.clickIndex;
            Send(up,near);
            if(pet.clickIndex!=clicksBefore+1||pet.flight.Side!=0||pet.flight.Position.X!=near-n/2)
                throw new InvalidDataException("Edge click moved");
            int launch=edge-sign*(n/2+Math.Max(95,(int)(n*.38f)));
            int close=sign<0?screen.Bounds.Left+16:screen.Bounds.Right-17;
            foreach(int end in new[]{close,edge+sign*15,launch})
            {
                Start(mid);
                pet.LoseOnUp=end==close;
                Send(move,end);
                Send(up,end);
                bool toss=end==launch;
                if(pet.flight.Airborne!=toss||!toss&&pet.flight.Side!=sign)
                    throw new InvalidDataException($"Release {sign}/{end}: {pet.flight.Side}, {pet.flight.Velocity}");
                float t=pet.Now;
                for(int i=1;i<=120;i++)Tick(t+i/60f,edge);
                if(pet.flight.Side!=sign||pet.flight.Airborne||Math.Abs(pet.flight.Position.X+n/2-edge)>n*.06f)
                    throw new InvalidDataException("Lost edge");
                if(end==close){Send(down,edge-sign*10);Send(up,edge-sign*10);}
                else {Tick(t+2.1f,mid);Tick(t+2.2f,edge);}
                if(pet.flight.Side!=0)throw new InvalidDataException("Peek exit");
            }
        }
        // No final WM_MOUSEMOVE: the up message carries the entire displacement.
        Start(mid);
        Send(up,r.Right-1);
        if(pet.flight.Side!=1)throw new InvalidDataException("Missed final pointer position");
        Start(mid);
        Send(move,mid+70);
        using var other=new Form();
        other.Capture=true;
        if(pet.held||pet.drag||pet.flight.Airborne)throw new InvalidDataException("Capture loss");
        other.Capture=false;
        Send(up,mid+70);
        if(pet.flight.Airborne)throw new InvalidDataException("Cancelled throw");
    }
}

