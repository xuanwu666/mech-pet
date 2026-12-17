cbuffer Pose : register(b0) {
    row_major float4x4 world[160];
    float4 face;
    float blink, yawn, time, extent;
    float3 extra; float wing;
    float2 gaze; float mood,dash;
    float level,beat,hour,minute,secondPhase,peekSide,hudAlpha,padding;
};
struct Input {
    float3 pos:POSITION;
    float4 color:COLOR;
    float3 normal:NORMAL;
    uint joint:BLENDINDICES;
    float kind:TEXCOORD;
};
struct Pixel {
    float4 pos:SV_POSITION;
    float4 color:COLOR;
    float2 uv:TEXCOORD0;
    float3 normal:TEXCOORD2;
    nointerpolation float kind:TEXCOORD1;
};
float3 sail(float u,float v,float side) {
    float w=smoothstep(0,1,wing);
    float f=1-u;
    float foldedY=-.76-1.76*u-.35*v*f;
    float foldedZ=.48-1.56*u-.46*v*f;
    float tip=sqrt(max(0,f));
    float lead=-.45-1.36*u-.26*u*f+.39*(tip-f);
    float hem=-1.81-tip*(.64+.58*u)-.15*sin(13*u)*f+.15*sin(3.14159*u);
    float chord=lead-hem;
    float openY=lerp(lead+.04*chord,hem-.04*chord,v)+.19*u*f*sin(3.14159*v);
    float openZ=.55-1.55*u*u-tip*(1.05+1.65*u)*v;
    float y=lerp(foldedY,openY,w);
    float z=lerp(foldedZ,openZ,w);
    float skin=3.34*sqrt(max(.01,1-y*y/11.4244-z*z/9.61));
    float rootY=-.37-2.16*v, rootZ=.55-1.05*v;
    float root=3.34*sqrt(1-rootY*rootY/11.4244-rootZ*rootZ/9.61)-.16;
    float x=lerp(skin+.035,lerp(root,6.95,u)-.18*u*f*v,w);
    return float3(side*x,y,z);
}
Pixel VS(Input v) {
    Pixel o;
    if(v.kind==8||v.kind==9) {
        float u=v.pos.x, t=v.pos.y, side=v.pos.z;
        float h=v.kind==9?0:t;
        float3 pt=sail(u,h,side);
        float3 axis=normalize(sail(u+.001,h,side)-sail(u-.001,h,side));
        float section=min(u,.999);
        float3 across=sail(section,h+.001,side)-sail(section,h-.001,side);
        float3 up=normalize(cross(axis,across))*side;
        v.normal=up;
        if(v.kind==9) {
            float angle=6.2831853*t;
            float width=lerp(.135,.39,wing)*(1-u)*(1-.54*u)+.085;
            float cap=sqrt(saturate(1-pow(saturate((u-.964)/.036),2)));
            float3 tangent=cross(axis,up);
            pt+=cap*width*(cos(angle)*up*.62+sin(angle)*tangent);
            v.normal=normalize(cos(angle)*up+.62*sin(angle)*tangent);
        }
        v.pos=pt;
        v.color=float4(u,t,side,1);
    }
    float3 p=mul(float4(v.pos,1),world[v.joint]).xyz;
    if(v.kind==2||(v.kind>=4&&v.kind<=7)) {
        float2 d=p.xy-float2(0,.54);
        float2 excess=max(abs(d)-8,0);
        p.xy=float2(0,.54)+sign(d)*(min(abs(d),8)+2.72*excess/(2.72+excess));
    }
    o.pos=float4((p.xy-float2(0,.54))/extent,.5-p.z*.04,1);
    o.color=v.color;
    float3x3 m=(float3x3)world[v.joint];
    o.normal=mul(v.normal/float3(dot(m[0],m[0]),dot(m[1],m[1]),dot(m[2],m[2])),m);
    o.kind=v.kind;
    o.uv=v.pos.xy;
    if(v.kind==2.5) o.uv=(v.pos.xy-float2(sign(world[v.joint][3].x-world[1][3].x)*.16,.18))/1.14;
    return o;
}
float coverage(float d,float aa) { return saturate(.5-d/aa); }
float capsule(float2 p,float2 axis) {
    return length(p-axis*clamp(dot(p,axis)/dot(axis,axis),-1,1));
}
float digit(float2 p,int number) {
    static const uint masks[10]={63,6,91,79,102,109,125,7,127,111};
    uint mask=masks[clamp(number,0,9)];
    float d=10;
    [unroll] for(int j=0;j<7;j++) {
        bool horizontal=j==0||j==3||j==6;
        float2 center=horizontal?float2(0,j==0?.68:j==3?-.68:0):
            float2(j<3?.39:-.39,j==1||j==5?.34:-.34);
        if((mask&(1u<<j))!=0)d=min(d,capsule(p-center,horizontal?float2(.31,0):float2(0,.246)));
    }
    return d-.095;
}
float4 PS(Pixel i):SV_TARGET {
    float4 c=i.color;
    float pulse=saturate(.53*level+1.6*beat);
    if(i.kind==10) {
        float2 p=float2(c.x*3.36,(c.y-.5)*2.48);
        float x=abs(p.x);
        int num=p.x<0?(x>1.51?(int)hour/10:(int)hour%10):(x>1.51?(int)minute%10:(int)minute/10);
        float d=digit(float2(x-(x>1.51?2.14:.88),p.y)*float2(sign(p.x),1),num);
        float dots=length(float2(p.x,abs(p.y)-.31))-.115;
        float aa=max(.012,fwidth(p.y));
        float a=max(coverage(d,aa),coverage(dots,aa)*(.61+.39*cos(6.283*secondPhase)));
        float glow=.35*exp(-7*max(0,min(d,dots)));
        float opacity=saturate(.74*a+glow)*(.92+.07*sin(i.pos.y*2.2-time*5));
        return float4(float3(.02+.24*a,.95,1)*opacity,opacity);
    }
    if(i.kind==9) {
        if(wing<=0) discard;
        float3 normal=normalize(i.normal);
        float light=saturate(dot(normal,float3(-.32,.79,.52)));
        float3 shell=lerp(float3(.62,.76,.9),float3(1,.985,.94),smoothstep(0,.75,light));
        return float4(lerp(float3(.07,.14,.26),shell,smoothstep(.32,.46,abs(normal.z))),1);
    }
    if(i.kind==8) {
        float u=c.x,v=c.y;
        float root=exp(-3.6*u), glow=exp(-3*v);
        float2 d=u-float2(.12,.28)-float2(.26,.49)*v*(1.35-.35*v);
        float veins=dot(exp(-900*d*d),float2(.15,.125))*sin(3.14159*v);
        float shine=saturate(.27+.33*root+.41*glow+veins+.04*cos(5*u+v-time));
        float opacity=saturate(.88+.08*root+.08*glow+veins)*smoothstep(0,.55,wing)
                     *smoothstep(0,.105,u)*(1-.32*smoothstep(.86,1,v));
        float3 tint=lerp(float3(.24,.77,.95),float3(.94,1,1),shine);
        return float4(tint*opacity,opacity);
    }
    if(i.kind==12) {
        // Undo the frame cant before normalizing each lens to [-1,1].
        float side=sign(i.uv.x);
        float x=i.uv.x-side*1.33;
        float2 q=float2(x/.8208,(i.uv.y-.99+side*x*(20./108.))/.6536);
        float edge=pow(abs(q.x),3)+pow(abs(q.y),3);
        float3 tint=lerp(float3(.11,.53,.77),float3(.38,.98,1),saturate(.54-.58*q.y));
        tint+=.095*smoothstep(.04,.06,.12-q.y-.14*q.x);
        tint*=1-.27*smoothstep(.66,1,edge);
        float3 n=normalize(i.normal);
        float sheen=.36*pow(saturate(dot(n,normalize(float3(-.34,.64,.69)))),9);
        float rim=.24*pow(1-saturate(n.z),2.5);
        float sweep=dot(n.xy,float2(.88,-.47))+.16*sin(time*.9);
        float aa=max(.003,fwidth(sweep));
        float band=.78*coverage(abs(sweep)-.043,aa)+.46*coverage(abs(sweep-.089)-.014,aa);
        float gloss=saturate(sheen+rim+band);
        tint=lerp(tint,1,gloss);
        float alpha=.89+.1*gloss;
        if(hudAlpha<=0) return float4(tint*alpha,alpha);

        float2 p=(float2(q.x*1.255,q.y)+float2(-.16,.13))*.72;
        float d=10;
        if(side<0) {
            float2 a=p+float2(.255,0);
            d=min(capsule(a,float2(.123,.172)),capsule(a,float2(-.123,.172)));
            float2 b=float2(abs(p.x-.202),p.y);
            d=min(d,capsule(b-float2(.157,0),float2(.057,.172)));
            d=min(d,capsule(b-float2(.05,-.034),float2(-.05,.138)));
        } else {
            [unroll] for(int j=-2;j<=2;j++) {
                float k=j*.167;
                d=min(d,capsule(p-float2(k,.63*k*k),float2(-.13*k,.104)));
            }
        }
        float width=max(.003,fwidth(p.y));
        d-=side<0?.046:.052;
        float hud=coverage(d,width)+.21*exp(-23*abs(d));
        float visibility=hudAlpha*(.88+.12*max(wing,pulse));
        float halo=coverage(d-.055,width*1.4);
        tint=lerp(tint,float3(.015,.24,.36),.74*halo*visibility);
        tint=lerp(tint,float3(.88,1,1),saturate(hud)*visibility);
        alpha=.89+.1*saturate(gloss+hud*visibility);
        return float4(tint*alpha,alpha);
    }
    if(i.kind>=3 && i.kind<8) {
        float x=c.x, y=c.y, a=abs(x);
        float3 ice=float3(.6,1,1);
        float3 blue=float3(.15,.72,.99);
        float opacity;
        float3 rgb;
        if(i.kind==4) {
            opacity=.36*exp(-3.7*x*x)*smoothstep(0,.062,min(y,1-y));
            rgb=lerp(blue,ice,.3+.3*cos(45*y-time));
        } else if(i.kind==5) {
            float h=x+.24*sin(3.14159*y);
            float width=pow(saturate(4*y*(1-y)),.52)*(1-.39*y);
            float r=abs(h)/max(.01,width);
            float pulse=.5+.5*sin(c.z*1.4-time*3);
            float vein=exp(-67*h*h)*(1-y);
            float soft=1-smoothstep(.64,1.06,r);
            opacity=soft*(.41+.22*y+.13*pulse+.21*vein);
            rgb=lerp(float3(.09,.55,.91),float3(.98,1,1),
                saturate(.27+.42*y+.33*h+.56*vein+.12*pulse+.18*r));
        } else if(i.kind==7) {
            opacity=(.23*exp(-4*x*x)+.69*exp(-42*x*x))*smoothstep(0,.04,min(y,1-y));
            rgb=float3(.8,1,1);
        } else {
            float r=max(a,abs(2*y-1));
            opacity=c.z*(.18*exp(-3*r*r)+.82*(1-smoothstep(.48,.82,r)));
            rgb=ice;
        }
        opacity=saturate(opacity*(1+.42*pulse+.24*dash));
        rgb+=pulse*(.13+.12*cos(28*y-time*10));
        return float4(saturate(rgb)*opacity,opacity);
    }
    float3 n=normalize(i.normal);
    if(i.kind==2) {
        c.a=saturate((1.48+pulse+dash)*c.a*sqrt(saturate(n.z)));
        c.rgb=saturate(c.rgb*(1.16+.55*pulse+.4*dash));
    } else {
        float d=dot(n,float3(-.32,.79,.52));
        float ramp=1-.35*smoothstep(.13,.27,d)-.65*smoothstep(.14,1,d);
        c.rgb*=pow(1-c.a*ramp,.454545);
        c.rgb*=lerp(float3(.69,.78,.94),1,smoothstep(-.45,.82,d));
        c.rgb+=.09*pow(saturate(dot(n,normalize(float3(-.42,.55,.8)))),28);
        c.a=1;
    }
    if(i.kind==11)
        c.rgb+=float3(.045,.065,.088)*pow(1-saturate(n.z),3);
    if(i.kind==2.5) {
        float r=length(i.uv);
        float glow=1-smoothstep(.12,.55,r);
        c.rgb=lerp(float3(.04,.61,.86),float3(.49,1,1),glow);
        c.rgb+=float3(.32,.24,.08)*pulse*(.8+.2*sin(time*6));
        c.rgb+=.35*exp(-65*dot(i.uv-float2(-.13,.16),i.uv-float2(-.13,.16)));
    }
    if(i.kind==1) {
        float2 p=i.uv-gaze;
        float2 m=i.uv-gaze*.28;
        float side=p.x<0?-1:1;
        float2 q=float2(abs(p.x)-1.16,p.y+1.79);
        float brightness=1;
        float dist;
        if(peekSide!=0) {
            float scale=side==-peekSide?1.10:1;
            dist=capsule(q/scale,float2(.17,0))-.37;
        } else if(mood==1 || mood==4) {
            float u=clamp(q.x,-.5,.5);
            float arc=mood==1?.16-1.16*u*u:-.23+.66*u*u;
            dist=length(q-float2(u,arc))-(mood==1?.083:.064);
            if(mood==4)brightness=.78+.09*sin(time*1.7);
        } else if(mood==2) {
            dist=length(q*float2(1,.94))-.47;
        } else if(mood==3) {
            float r=length(q);
            float a=atan2(q.y,q.x+1e-6)-time*2;
            float spiral=abs(frac(r/.32-a/6.283185+.5)-.5)*.32;
            dist=max(min(spiral,r)-.068,r-.52);
        } else if(mood==7) {
            float twinkle=sin(time*3+side);
            float2 v=abs(q)/float2(.54,.60);
            float2 ray=float2(max(v.x,v.y),min(v.x,v.y));
            float2 axis=float2(-.55,.32);
            float2 d=ray-float2(.87,0);
            dist=.55*length(d-axis*saturate(dot(d,axis)/dot(axis,axis)));
            if(ray.x*.32+ray.y*.55<.87*.32)dist=-dist;
            dist-=.069+.008*twinkle;
            brightness=.95+.05*twinkle;
        } else if(mood==8) {
            dist=capsule(float2(q.x,abs(q.y)) - float2(0,.17),float2(.41,.17))-.136;
        } else if(mood==6 || mood==9) {
            float lid=mood==9?-.11:.025+.045*side-.07*q.x;
            float base=capsule(q,float2(.18,0))-.38;
            float h=saturate(.5+.5*(base-q.y+lid)/.16);
            dist=lerp(q.y-lid,base,h)+.16*h*(1-h);
        } else {
            float scale=mood==5&&side>0?1.12:1;
            q.y-=mood==5?.065*side:0;
            dist=capsule(q/scale,float2(.17,0))-.38;
        }
        dist=lerp(dist,capsule(p-float2(side*1.16,-1.89),float2(.47,0))-.06,blink);
        float eye=coverage(dist,max(.001,fwidth(dist)*.9));

        float span=.37, curve=.10;
        if(mood==1){span=.49;curve=.19;}
        if(mood==3){span=.32;curve=0;}
        if(mood==4){span=.15;curve=.024;}
        if(mood==5){span=.28;curve=.086;}
        if(mood==6){span=.36;curve=.08;}
        if(mood==7){span=.43;curve=.16;}
        if(mood==8){span=.24;curve=0;}
        if(mood==9){span=.30;curve=.015;}
        if(peekSide!=0){span=.33;curve=.13;}
        float u=clamp(m.x/span,-1,1);
        float arc=curve*u*u;
        if(mood==3)arc=.065*sin(3.5*u);
        if(mood==6)arc+=.075*u;
        float md=length(m-float2(span*u,-2.60+arc))-.066;
        if(mood==2)md=abs(length(m+float2(0,2.57))-.143)-.052;
        md=lerp(md,length(m+float2(0,2.58))-.16,yawn);
        md=lerp(md,capsule(m+float2(0,2.56),float2(.29,0))-.055,blink);
        float mouth=coverage(md,max(.001,fwidth(md)*.9));
        float glow=exp(-6*max(dist,0))+.68*exp(-9*max(md,0));
        c.rgb+=.75*float3(.01,.21,.29)*glow*brightness;
        float top=saturate(.5+q.y);
        float3 cyan=lerp(float3(.19,.89,.98),float3(.49,1,1),top);
        c.rgb=lerp(c.rgb,cyan*brightness,eye);
        c.rgb=lerp(c.rgb,float3(.32,.985,1)*brightness,mouth);
    }
    return float4(c.rgb*c.a,c.a);
}
