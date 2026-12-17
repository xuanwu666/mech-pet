using System.Numerics;
using static System.MathF;

sealed class Motion(int? seed=null)
{
    public bool Follow=true,Roam=true,AutoSleep=true;
    public const float Period=4.8f, Diameter=6.8f;
    float energy=1,vy,wing,wingRate,wingHold,heldWing;
    const float blinkLength=.14f;
    static readonly int[] moods=[1,5,6,7,9];
    float nextMood, moodEnd;
    int mood;
    Vector3 extra;
    public int State {get;private set;}
    Point previousCenter;
    bool initialized;
    readonly Random rng=seed.HasValue?new Random(seed.Value):Random.Shared;
    Vector2 dragVelocity;
    public int Selected;
    internal bool CanWander(float t)=>t>=activeUntil;
    internal float Energy=>energy;
    public bool ShowRibbon=false;
    float hoverTime,hudAlpha;
    public bool ShowGoggles=true;
    bool showWings=true;
    public bool ShowWings
    {
        get=>showWings;
        set
        {
            showWings=value;
            if(!value) wing=heldWing=wingRate=wingHold=0;
        }
    }
    public float Wing=>wing;
    public Vector2 Wander,Music;
    public Flight? Flight;
    public bool Paused,ShowClock;
    float transition=-1;
    int shown;
    Vector2 gaze;
    public int Mode {get;private set;}
    static readonly float[] periods=[Period,6.6f,5.8f,8f,9f];
    int prior;
    float start,previousStart,end;
    record struct Path(Vector4 Body,Vector4 Action,Vector2 Walk);
    static Path Track(int mode,float age)
    {
        float u=age/periods[mode]%1,a=Tau*u,s=Sin(a),c=Cos(a);
        switch(mode)
        {
            case 1:
                float up=u<.25f?.5f-.5f*Cos(PI*u*4):u<.36f?1:u<.92f?.5f+.5f*Cos(PI*(u-.36f)/.56f):0;
                return new(new(.74f*Sin(2*a),1.94f*(up-.5f),12*s,7*Cos(2*a)),
                    new(4*c,u is >=.35f and <.9f?1:0,u<.25f?.48f*Sin(4*PI*u):0,0),default);
            case 2:return new(new(1.22f*s,1.19f*s*s-.55f,13*c,16*s),new(5*c,0,0,0),default);
            case 3:return new(new(.13f*s,.19f*Sin(2*a),27*s,6*s),new(9*c,0,0,s),default);
            case 4:return new(new(.56f*s,.42f*Sin(2*a),19*c,-9*c),new(6*s,0,.13f,0),new(.26f*s,.105f*Sin(2*a)));
            default:return new(new(.8f*Sin(a-.56f),-.91f*c,15*s,-7*c),new(8*c,0,0,0),default);
        }
    }
    Path IdlePath(float t)
    {
        if(end==0)end=Period*rng.Next(1,4);
        while(t>=end)
        {
            prior=Mode;
            previousStart=start;
            start=end;
            do Mode=rng.Next(10) switch {<2=>0,<6=>1,<7=>2,<9=>3,_=>4};while(Mode==prior);
            end+=periods[Mode]*rng.Next(1,4);
        }
        var a=Track(prior,t-previousStart);
        var b=Track(Mode,t-start);
        float k=.5f-.5f*Cos(PI*Min(1,(t-start)/1.8f));
        return new(Vector4.Lerp(a.Body,b.Body,k),Vector4.Lerp(a.Action,b.Action,k),Vector2.Lerp(a.Walk,b.Walk,k));
    }
    public int Fps {get;private set;}=30;
    float last,activity,activeUntil=-1,nextBlink,until,shake,lastTurn,clock;
    float yaw,pitch,roll,lag,speed,idleBob;
    float musicActive,danceBounce,danceBounceVel,danceSway,danceNod,beatSign=1,nextBeat;
    float danceLift;
    Vector4 face;
    int reaction;
    Point previous;
    Vector2 direction;
    public void Touch(float t)
    {
        activity=t;
        activeUntil=t+3.6f;
        if(Selected==4) Selected=0;
    }
    public void React(int kind,float t,float duration)
    {
        Touch(t);
        reaction=kind;
        until=t+duration;
    }
    public Pose Step(float t,Point cursor,Point center,float scale,bool drag)
    {
        float dt=Math.Clamp(t-last,.001f,.1f);
        Vector2 delta=new(cursor.X-previous.X,cursor.Y-previous.Y);
        Vector2 local=new(cursor.X-center.X,cursor.Y-center.Y);
        if(last>0 && delta!=Vector2.Zero)
        {
            if(local.Length()<=scale*.71f)activeUntil=t+3.6f;
            activity=t;
            if(drag && delta.Length()>dt*scale*1.25f)
            {
                var dir=Vector2.Normalize(delta);
                if(Vector2.Dot(dir,direction)<-.45f)
                {
                    shake=t-lastTurn<.55f?shake+1:1;
                    lastTurn=t;
                    if(shake>=2) React(3,t,2.6f);
                }
                direction=dir;
            }
        }
        if(!drag){direction=default;shake=0;}
        if(drag||Flight?.Airborne==true) Touch(t);
        previous=cursor;
        last=t;
        float idle=t-activity;
        bool playing=Music.X>.06f||Music.Y>.08f;
        bool autoSleep=AutoSleep&&idle>=90&&Selected==0&&!playing&&musicActive<=.15f;
        int state=t<until?reaction:autoSleep?4:Selected;
        if(state!=0 || drag)
            nextMood=moodEnd=0;
        else
        {
            if(nextMood==0) nextMood=t+8f+7*rng.NextSingle();
            if(t>=nextMood)
            {
                mood=moods[rng.Next(moods.Length)];
                moodEnd=t+2.4f+1.4f*rng.NextSingle();
                nextMood=t+8f+7*rng.NextSingle();
            }
            if(t<moodEnd) state=mood;
        }
        var f=Flight;
        float lean=f?.Lean??0,dash=f?.Dash??0;
        int peekSide=f?.Side??0;
        if(peekSide!=0)state=10;
        State=state;
        bool asleep=state==4;
        bool canDance=!drag&&!asleep&&!Paused&&f?.Side==0&&f?.Airborne!=true;
        bool dancing=canDance&&playing;
        musicActive+=((dancing?1:0)-musicActive)*(1-Exp(-dt*(dancing?7f:4f)));
        if(musicActive<.001f)musicActive=0;
        if(dancing&&t>=nextBeat&&Music.Y>.24f)
        {
            beatSign=-beatSign;
            nextBeat=t+.38f;
            danceBounceVel+=4.6f*Math.Clamp(Music.Y,.45f,1f);
        }
        // Keep the damped spring stable across slower idle frames.
        int bounceSteps=(int)Ceiling(dt*120);
        float subDt=dt/bounceSteps;
        const float bounceOmega=11.5f;
        for(int i=0;i<bounceSteps;i++)
        {
            danceBounceVel-=subDt*(bounceOmega*bounceOmega*danceBounce+2*.68f*bounceOmega*danceBounceVel);
            danceBounce=Math.Clamp(danceBounce+subDt*danceBounceVel,-.32f,.68f);
        }
        float level=dancing?Music.X:0;
        danceSway+=(beatSign*Math.Clamp(level*1.15f,0,1)-danceSway)*(1-Exp(-dt*4.8f));
        danceNod+=(level*4.5f+danceBounce*14f-danceNod)*(1-Exp(-dt*14f));
        float blend=canDance?musicActive:0;
        float musicYaw=blend*danceSway*9.0f;
        float musicRoll=blend*danceSway*13.5f;
        float musicDrift=blend*danceSway*.45f;
        bool hovered=!drag&&!asleep&&!Paused&&local.Length()<=scale*.30f;
        hoverTime=hovered?hoverTime+dt:0;
        float hudGoal=hoverTime>=1f?1f:0f;
        hudAlpha+=(hudGoal-hudAlpha)*(1-Exp(-dt*(hudGoal>hudAlpha?2.2f:3.2f)));
        if(hudAlpha<.002f)hudAlpha=0;
        if(hudAlpha>.998f)hudAlpha=1;

        bool free=t>=activeUntil&&Roam&&!drag&&!asleep&&!Paused&&Abs(lean)<.05f&&dash<.05f&&f?.Airborne!=true;
        static float Smooth(float a){a=Math.Clamp(a,0,1);return a*a*(3-2*a);}
        float yawn=asleep&&idle is >=90 and <92?Sin((idle-90)*PI/2):0;
        if(state!=shown&&transition<0)transition=t;
        float progress=transition<0?1:(t-transition)/.12f;
        if(progress>=.5f&&shown!=state)
        {
            shown=state;
            progress=.5f;
            transition=t-.06f;
        }
        if(progress>=1)transition=-1;
        Vector4 target=shown switch {
            1=>Vector4.UnitX,2=>Vector4.UnitY,3=>Vector4.UnitZ,4=>Vector4.UnitW,_=>default};
        Vector3 next=shown switch {5=>Vector3.UnitX,6=>Vector3.UnitY,7=>Vector3.UnitZ,_=>default};
        face=target;
        extra=next;
        Fps=musicActive>.02f||free||f?.Airborne==true||dash>.01f||Abs(lean)>.01f||transition>=0||drag||t<activeUntil?60:asleep&&face.W>.98f&&yawn==0?12:30;
        float blink=0;

        if(state!=0) nextBlink=0;
        else
        {
            float interval()=>3.5f+1.3f*rng.NextSingle();
            if(nextBlink==0) nextBlink=t+interval();
            float b=(t-nextBlink)/blinkLength;
            if(b>=1) nextBlink=(b>3?t:nextBlink)+interval();
            else if(b>=0 && (nextMood==0 || nextBlink+blinkLength<nextMood))
                blink=Smooth(b<.42f?b/.42f:(1-b)/.58f);
        }
        if(progress<1)blink=Max(blink,Smooth(1-Abs(2*progress-1)));
        clock+=dt;
        var path=IdlePath(clock);
        float damp=1-Exp(-dt*7);
        energy+=((free?1:0)-energy)*(1-Exp(-dt*(free?1.1f:4.5f)));
        float oldY=idleBob,oldRoll=roll,oldYaw=yaw;
        idleBob=path.Body.Y*energy;
        // Scale spring travel to scene units and limit the initial kick.
        if(blend>0||danceLift!=0)
        {
            float idleStep=idleBob-oldY;
            danceLift+=Math.Clamp(blend*danceBounce*4.4f-danceLift,-5f*dt-idleStep,5f*dt-idleStep);
        }
        float bob=idleBob+danceLift;
        float drift=path.Body.X*energy+musicDrift;
        Wander=path.Walk*energy;
        float focus=Follow&&!asleep?Max(1-Smooth((local.Length()/scale-.38f)/.6f),
            1-Smooth((t-activeUntil)/.55f)):0;
        float x=path.Body.Z*energy,y=path.Action.X*energy;
        x+=(25*Math.Clamp(local.X/(scale*.85f),-1,1)-x)*focus;
        y+=(15*Math.Clamp(local.Y/(scale*.65f),-1,1)-y)*focus;
        float vx=Math.Clamp((f?.Velocity.X??0)/720,-1,1);
        x= x*(1-Abs(lean)) + 24*lean + 23*vx;
        x+=musicYaw;
        y+=dash*13+blend*danceNod;
        Vector2 look=new(x/28+path.Action.W*energy,-y/18);
        if(Follow&&local.Length()>1)look=Vector2.Lerp(look,Vector2.Normalize(local),focus*.78f);
        gaze=Vector2.Lerp(gaze,Vector2.Clamp(look,new(-1),new(1))*.18f,damp);
        if(peekSide!=0)gaze=new(-.18f*peekSide,0);
        yaw+=(Math.Clamp(x,-36,36)-yaw)*damp;
        pitch+=((asleep?11:y)-pitch)*damp;
        roll+=(path.Body.W*energy-12*lean-14*vx+musicRoll-roll)*damp;
        float angular=(yaw-oldYaw)/dt;
        float vertical=initialized?(idleBob-oldY)/dt:0;
        float acceleration=(vertical-vy)/dt;
        vy=vertical;
        int steps=(int)Ceiling(dt*120);
        for(int i=0;i<steps;i++)
        {
            float h=dt/steps;
            speed+=(-100*lag-12*speed+12*angular+10*(roll-oldRoll)/dt+28*acceleration)*h;
            lag=Math.Clamp(lag+speed*h,-6.5f,6.5f);
        }
        Vector2 move=initialized&&(drag||f!=null)?new(center.X-previousCenter.X,previousCenter.Y-center.Y):default;
        previousCenter=center;
        initialized=true;
        dragVelocity=Vector2.Lerp(dragVelocity,Vector2.Clamp(move*(2*Scene.FixedExtent/(scale*dt)),new(-55),new(55)),1-Exp(-dt*18));
        if(ShowWings)
        {
            float down=drag ? -move.Y*2*Scene.FixedExtent/(scale*dt) : free ? -vertical : 0;
            float rawGoal=drag?Smooth(down/.6f):Max(path.Action.Y*energy,Smooth(down/.8f));
            if(!drag&&f!=null&&!Paused)rawGoal=Max(rawGoal,Smooth(f.Velocity.Y/22));
            if(t>=wingHold)heldWing=0;
            if(rawGoal>.14f)
            {
                heldWing=Max(heldWing,rawGoal);
                wingHold = t + .21f;
            }
            float goal=heldWing;
            // Exact critical damping. Reach 95% in 180/340 ms.
            float omega = 4.744f / (goal > wing ? .18f : .34f);
            float err=wing-goal,term=wingRate+omega*err,decay=Exp(-omega*dt);
            wing=goal+(err+term*dt)*decay;
            wingRate=(wingRate-omega*term*dt)*decay;
            if(wing<=0 || wing>=1 || Abs(wing-goal)<.0003f && Abs(wingRate)<.004f)
            {
                wing=Math.Clamp(wing,0,1);
                if(Abs(wing-goal)<.0003f) wing=goal;
                wingRate=0;
            }
        }
        return new(yaw,pitch+8*wing,Math.Clamp(roll+(f?.Impact??0),-32,32),bob+(f?.Jump??0),lag,t,face,blink,yawn,
            Math.Clamp(angular*.0006f,-.09f,.09f),drift,.115f*vertical+energy*path.Action.Z+.72f*dash+.48f*Music.X+1.5f*Music.Y,
            dragVelocity,extra,wing,gaze,shown,Music,ShowClock?DateTime.Now:null,f?.Impulse??default,dash,shown==10?peekSide:0,ShowRibbon,ShowGoggles,hudAlpha);
    }
}
