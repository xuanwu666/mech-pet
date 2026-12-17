using System.Numerics;
using static System.MathF;
using V=System.Numerics.Vector3;

sealed class Ribbon
{
    public const string Image="smoke_B_maglev.png";
    V previousBody;
    static float Weight(float d)
    {
        float u=d<0?-d/10:d/7;
        return u*u*(3-2*u);
    }
    public readonly Vertex[] Data=new Vertex[8192];
    public int Count;
    readonly V[] nodes=new V[35], speed=new V[35], goal=new V[35];
    internal float ApexHeight=>nodes[17].Y;
    internal V ApexOffset=>nodes[17]-goal[17];
    Matrix4x4 toBody,fromBody;
    float last=-1;

    // The two emitters pin knots 7 and 27.
    public void Update(Pose p, Matrix4x4 body)
    {
        Count=0;
        if(p.ShowRibbon) UpdateRibbon(p,body);
        else last=-1;
        if(p.Clock!=null)
        {
            V center=new(p.Drift,7.65f+p.Bob,9);
            V x=3.36f*V.UnitX,y=1.24f*V.UnitY;
            Quad(center-x-y,center+x-y,center-x+y,center+x+y,0,1,10,0);
        }
    }

    void UpdateRibbon(Pose p, Matrix4x4 body)
    {
        float t=p.Time;
        float pulse=p.Music.X+2*p.Music.Y;
        for(int i=0;i<=34;i++)
        {
            int side=i<17?-1:1;
            int k=Math.Abs(i-17);
            V v;
            if(k<=10)
            {
                float a=k*PI/20, b=Sin(a);
                v=new(side*(6.66f*b-3.13f*Pow(b,8)),(3.48f+.22f*p.WingOpen)*Cos(a)-.53f,
                    -4.36f*Cos(a)+.25f);
                v.Y+=(.07f+.33f*pulse)*Sin(t*2+i*.44f)*Cos(a);
            }
            else
            {
                float u=(k-10)/7f;
                float wave=Sin(t*2.4f-5*u+side);
                v=new(side*(3.53f+2.21f*(1-Cos(PI*u))*.5f+.73f*Sin(1.86f*PI*u)*u)
                    +u*(.77f+.24f*pulse)*wave,
                    -.53f-5.16f*u+.36f*u*Cos(t*2-4*u),
                    .25f+.29f*Sin(u*5)-.68f*u+1.1f*u*wave);
            }
            goal[i]=V.Transform(v,body);
        }
        float dt=t-last;
        if(last<0||dt<0||dt>.22f)
        {
            goal.CopyTo(nodes,0);
            Array.Clear(speed);
            dt=0;
        }
        V bodyVel=dt>0?(body.Translation-previousBody)/dt+new V(p.DragVelocity,0):default;
        previousBody=body.Translation;
        float attenuation=Math.Clamp((bodyVel.Length()-16f)/28,0,1);
        float upperGain=.85f*attenuation*attenuation*(3-2*attenuation);
        if(p.Impulse!=default)
            for(int i=0;i<35;i++)speed[i]-=new V(p.Impulse,0)*((Math.Abs(i-17)<=10?.022f:.033f)*Weight(Math.Abs(i-17)-10));
        nodes[7]=goal[7];
        nodes[27]=goal[27];
        last=t;
        int steps=(int)Ceiling(dt*120);
        for(int step=0;step<steps;step++)
        {
            float h=dt/steps;
            for(int i=0;i<35;i++)
            {
                int d=Math.Abs(i-17)-10;
                if(d==0)continue;
                float weight=Weight(d);
                float omega=d>0?17-1.64f*d:16f-3.8f*weight;
                V error=goal[i]-nodes[i];
                V tension=2*error;
                if(i>0)tension+=nodes[i-1]-goal[i-1];
                else tension-=error;
                if(i<34)tension+=nodes[i+1]-goal[i+1];
                else tension-=error;
                speed[i]+=h*(omega*omega*error-(d>0?1.55f:2.4f)*omega*speed[i]+65*tension-(d>0?5.2f:upperGain)*weight*bodyVel);
            }
            for(int i=0;i<35;i++)
            {
                float d=Math.Abs(i-17)-10;
                V offset=nodes[i]+speed[i]*h-goal[i];
                float limit=d<=0?.85f*Weight(d):.46f*d;
                nodes[i]=goal[i]+offset*Min(1,limit/Max(.001f,offset.Length()));
                if(d==0)speed[i]=default;
            }
        }
        fromBody=body;
        Matrix4x4.Invert(body,out toBody);
        Strip(0,34,4,t);
        {
            for(int side=-1;side<=1;side+=2)
            for(int i=0;i<21;i++)
            {
                float a=i*15.25f/20;
                Strip(17+side*a,17+side*Min(17,a+2.38f-.54f*a/15.25f),5,t);
            }
            Strip(0,34,7,t);
        }
        for(int side=0;side<2;side++)
        for(int i=0;i<34;i++)
        {
            float f=(t*.59f+i*.618f)%1;
            float u=i*.5f;
            V c=Sample(side==0?u:34-u)+new V(.85f*Sin(i*24+t*1.6f),.68f*Cos(i*8+t)-f*.88f,.09f);
            float r=.031f+.061f*Sin(f*PI);
            Quad(c-r*V.UnitX,c+r*V.UnitX,c-r*V.UnitX+r*2*V.UnitY,c+r*V.UnitX+r*2*V.UnitY,
                0,1,6,Sin(f*PI));
        }
    }
    V Sample(float x)
    {
        int i=Math.Clamp((int)x,0,33);
        float u=x-i;
        V a=nodes[i], b=nodes[i+1];
        V m=(b-nodes[Math.Max(0,i-1)])*.5f, n=(nodes[Math.Min(34,i+2)]-a)*.5f;
        return V.Lerp(a,b,u*u*(3-2*u))+u*(1-u)*((1-u)*m-u*n);
    }
    // Keep the full strip behind the shell or outside the ears, including the emitter neck.
    V ClearHead(V point,float d,float side)
    {
        if(d>10.5f)return point;
        V local=V.Transform(point,toBody);
        if(d<=5)local.Z=Min(local.Z,-3.22f);
        if(d>=4.75f)local.X=side*Max(side*local.X,3.46f);
        return V.Transform(local,fromBody);
    }
    void Strip(float start,float end,int kind,float t)
    {
        V left=default,right=default;
        int count=kind==5?16:272;
        for(int i=0;i<=count;i++)
        {
            float u=i/(float)count,x=start+(end-start)*u;
            V c=Sample(x);
            V tangent=V.Normalize(Sample(x+.03f)-Sample(x-.03f));
            float drop=Max(0,(Abs(x-17)-10)/7);
            float d=Abs(x-17),side=x<17?-1:1;
            float phase=d*.83f-t*3+side*.52f;
            float neck=Exp(-(d-10)*(d-10)*.54f);
            float w=(1.07f-.76f*neck)*(1-.31f*drop);
            float twist=.32f*Sin(phase)+side*(1.16f*Exp(-Pow((d-6.7f)/1.46f,2))
                -1.55f*Exp(-Pow((d-12.6f)/1.58f,2))+.62f*drop);
            V axis=V.Cross(tangent,V.UnitZ);
            if(axis.LengthSquared()<1e-7f)axis=V.UnitX;
            axis=V.Transform(V.Normalize(axis),Quaternion.CreateFromAxisAngle(tangent,twist*.48f));
            if(kind==5)
            {
                float pulse=Sin(start*3.9f-t*3.2f);
                c+=axis*w*((u-.42f)*(.74f+.19f*pulse)+.14f*Sin(phase))
                    +V.UnitZ*(.08f+.23f*Sin(PI*u));
                w*=.43f*(1-.43f*drop);
            }
            if(kind==7)
            {
                c+=axis*w*.33f*Sin(phase)+V.UnitZ*.34f;
                w=.14f;
            }
            V across=axis*w;
            V a=ClearHead(c-across,d,side),b=ClearHead(c+across,d,side);
            if(i>0) Quad(left,right,a,b,(i-1f)/count,u,kind,start);
            left=a;right=b;
        }
    }
    void Quad(V a,V b,V c,V d,float u,float v,int kind,float phase)
    {
        V normal=V.Cross(b-a,c-a);
        normal=normal.LengthSquared()>1e-9f?V.Normalize(normal):V.UnitZ;
        Vertex Pt(V pos,float x,float y)=>new(pos,new(x,y,phase,1),normal,159,kind);
        Data[Count++]=Pt(a,-1,u);Data[Count++]=Pt(b,1,u);Data[Count++]=Pt(c,-1,v);
        Data[Count]=Data[Count-1];Count++;
        Data[Count]=Data[Count-3];Count++;
        Data[Count++]=Pt(d,1,v);
    }
}
