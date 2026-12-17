using System.Numerics;
using static System.MathF;

sealed class Flight
{
    readonly Queue<(float t,Vector2 p)> trail=new();
    Vector2 pos,anchor;
    public Vector2 Velocity,Impulse;
    public bool Peek=true,Airborne;
    public int Side;
    public float Lean,Impact,Jump,Dash;
    float shock,spin,hop=1;
    bool returning,caught,peekArmed;
    float peekReady;
    Point lastPeekMouse;
    void EnterPeek(int side,float t,int n)
    {
        peekSize=n;
        Side=side;
        Airborne=returning=false;
        Velocity=default;
        peekReady=t+1;
        peekArmed=false;
    }
    public bool Settled=>!Airborne&&!returning&&Side==0;
    public Point Position=>new((int)Round(pos.X),(int)Round(pos.Y));
    public void HoldPosition()
    {
        if(!Airborne&&!returning)anchor=pos;
    }
    public void BeginDrag(Point origin,float pressedAt)
    {
        Reset(origin);
        Track(pressedAt,origin);
    }
    public void ExitPeek(float t,Motion m)
    {
        if(Side==0)return;
        // Move clamps this destination using the current work area.
        anchor=pos-new Vector2(Side*peekSize*.75f,peekSize*.18f);
        Side=0;
        returning=true;
        m.React(1,t,1.3f);
    }
    int peekSize;
    public void Reset(Point p)
    {
        anchor=pos=new(p.X,p.Y);
        Side=0;
        Velocity=Impulse=default;
        shock=Impact=0;
        returning=Airborne=false;
        trail.Clear();
    }
    public void Track(float t,Point p)
    {
        while(trail.Count>0&&t-trail.Peek().t>.08f)trail.Dequeue();
        pos=new(p.X,p.Y);
        trail.Enqueue((t,pos));
    }
    static int MouseEdge(Point mouse,Rectangle bounds)=>
        mouse.X<=bounds.Left+16?-1:mouse.X>=bounds.Right-1-16?1:0;

    public void Release(float t,Point p,Point mouse,Rectangle screenBounds,int n)
    {
        Track(t,p);
        var first=trail.Peek();
        Reset(p);
        Velocity=Vector2.Clamp((pos-first.p)/Max(.016f,t-first.t),new(-3500),new(3500));
        int mouseSide=MouseEdge(mouse,screenBounds);
        if(Peek&&mouseSide!=0){EnterPeek(mouseSide,t,n);return;}
        Airborne=Velocity.Length()>215;
        if(!Airborne)Velocity=default;
    }
    public Point Move(float t,float dt,Rectangle r,int n,Point mouse,bool chase,bool pause,Motion m)
    {
        // Let transparent camera padding extend beyond the work area.
        float padX=n*.30f, padTop=n*.28f, padBottom=n*.21f;
        Vector2 lo=new(r.Left-padX,r.Top-padTop);
        Vector2 hi=Vector2.Max(lo,new(r.Right-n+padX,r.Bottom-n+padBottom));
        Vector2 target=new(mouse.X-n*.5f,mouse.Y-n*.5f);
        Vector2 Clamp(Vector2 p)=>Vector2.Clamp(p,lo,hi);
        float ease=1-Exp(-dt*9);
        Impulse=default;
        shock*=Exp(-dt*6);
        spin+=dt*30;
        Impact=shock*Cos(spin);
        hop=Min(1,hop+dt*2);
        Jump=.57f*Sin(PI*hop);
        if(pause)return Position;
        if(!chase)caught=false;
        float power=0;
        if(chase&&Side==0)
        {
            returning=Airborne=false;
            var error=Clamp(target)-pos;
            float distance=error.Length();
            power=Math.Clamp(distance/180,0,1);
            if(distance>95) {caught=false;m.React(8,t,.19f);}
            if(distance<24&&!caught){caught=true;hop=0;m.React(1,t,1.1f);}
            Velocity=Vector2.Lerp(Velocity,error*Min(8,1550/Max(1,distance)),1-Exp(-dt*13));
            pos=anchor=pos+Velocity*dt;
        }
        else if(Side!=0)
        {
            float x=Side<0?r.Left-.46f*n:r.Right-.54f*n;
            pos=Vector2.Lerp(pos,new(x,Clamp(pos).Y),ease);
            Velocity=default;
            Vector2 head=new(Side<0?r.Left+n*.06f:r.Right-n*.06f,pos.Y+n*.5f);
            float headDist=Vector2.Distance(new(mouse.X,mouse.Y),head);
            if(t>=peekReady&&headDist>Math.Max(180,n*.85f))peekArmed=true;
            if(!Peek||t>=peekReady&&peekArmed&&mouse!=lastPeekMouse&&headDist<=Math.Max(68,n*.26f))ExitPeek(t,m);
            lastPeekMouse=mouse;
        }
        else if(Airborne)
        {
            for(float left=dt;left>0&&Airborne;left-=1/120f)
            {
                float h=Min(left,1/120f);
                float sail=Velocity.Y>0?m.Wing:0;
                Velocity.X+=(sail*155*Sin(t*4)-1.18f*Velocity.X)*h;
                Velocity.Y+=(870-440*sail-(.68f+2.45f*sail)*Velocity.Y)*h;
                pos+=Velocity*h;
                var before=Velocity;
                if(pos.X<=lo.X&&Velocity.X<0||pos.X>=hi.X&&Velocity.X>0)
                {
                    if(Peek)
                    {
                        pos=Clamp(pos);
                        EnterPeek(Velocity.X<0?-1:1,t,n);
                        break;
                    }
                    Velocity.X*=-.68f;
                }
                if(pos.Y<=lo.Y&&Velocity.Y<0||pos.Y>=hi.Y&&Velocity.Y>0)Velocity.Y*=-.68f;
                pos=Clamp(pos);
                if(before!=Velocity)
                {
                    Vector2 change=Velocity-before;
                    float force=change.Length();
                    if(force>115)
                    {
                        shock=CopySign(Min(22,force*.025f),change.X!=0?change.X:change.Y);
                        spin=0;
                        Impulse=new(change.X,-change.Y);
                        m.React(force>1200?3:2,t,force>1200?2.3f:.55f);
                    }
                    if(pos.Y==hi.Y&&Abs(Velocity.Y)<48)
                    {
                        Velocity.Y=0;
                        if(Abs(Velocity.X)<45)
                        {
                            Airborne=false;
                            Velocity=default;
                        }
                    }
                }
            }
            anchor=pos;
        }
        else
        {
            var old=pos;
            if(returning)anchor=Clamp(anchor);
            var offset=m.Roam&&!returning&&m.CanWander(t)?m.Wander*n:default;
            pos=Vector2.Lerp(pos,Clamp(anchor+offset),ease);
            Velocity=(pos-old)/dt;
            if(returning&&Vector2.Distance(pos,anchor)<1)returning=false;
        }
        Dash+=(power-Dash)*ease;
        Lean+=(-Side-Lean)*ease;
        return Position;
    }
}
