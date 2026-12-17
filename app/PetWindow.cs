using Microsoft.Win32;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.ComponentModel;

partial class PetWindow : Form
{
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string User="user32",Gdi="gdi32",Kernel="kernel32";
    [DllImport(User)] static extern bool GetCursorPos(out Point p);
    [DllImport(User,SetLastError=true)] static extern bool UpdateLayeredWindow(nint hwnd,nint screen,ref Point dest,ref Size size,nint dc,ref Point source,int key,ref uint blend,int flags);
    [DllImport(Gdi)] static extern nint CreateCompatibleDC(nint dc);
    [DllImport(Gdi)] static extern nint CreateDIBSection(nint dc,int[] info,int usage,out nint bits,nint section,int offset);
    [DllImport(Gdi)] static extern nint SelectObject(nint dc,nint obj);
    [DllImport(Gdi)] static extern bool DeleteObject(nint obj);
    [DllImport(Gdi)] static extern bool DeleteDC(nint dc);
    [DllImport(User)] static extern nint CreatePopupMenu();
    [DllImport(User,CharSet=CharSet.Unicode)] static extern bool AppendMenu(nint menu,int flags,nint id,string title);
    [DllImport(User)] static extern int TrackPopupMenu(nint menu,int flags,int x,int y,int reserved,nint window,nint rect);
    [DllImport(User)] static extern bool DestroyMenu(nint menu);
    [DllImport(User)] static extern bool SetForegroundWindow(nint hwnd);
    [DllImport(Kernel)] static extern nint CreateWaitableTimerExW(nint attributes,nint name,int flags,int access);
    [DllImport(Kernel)] static extern bool SetWaitableTimer(nint timer,ref long due,int period,nint callback,nint data,bool resume);
    [DllImport(Kernel)] static extern bool CloseHandle(nint h);
    [DllImport(User)] static extern uint MsgWaitForMultipleObjectsEx(int count,ref nint timer,uint timeout,int mask,int flags);

    [DllImport(User)] static extern short GetAsyncKeyState(int key);
    [DllImport(User)] static extern nint GetForegroundWindow();
    [DllImport(User)] static extern bool IsIconic(nint h);
    [DllImport(User)] static extern bool GetWindowRect(nint h,out Rectangle rect);
    [DllImport(User,CharSet=CharSet.Unicode)] static extern int GetClassName(nint h,System.Text.StringBuilder name,int size);
    [DllImport(User)] static extern int GetWindowLongW(nint h,int index);
    [DllImport(User)] static extern int SetWindowLongW(nint h,int index,int value);
    readonly Flight flight=new();
    readonly AudioMeter audio=new(live:true);
    bool music=true,laser,autoFade=true,full;
    float check,lastFrame,alpha=1;
    int opacity;
    static readonly int[] levels=[100,80,60,40,25];
    bool Fullscreen(Rectangle bounds)
    {
        var h=GetForegroundWindow();
        if(h==0||h==Handle||IsIconic(h)||!GetWindowRect(h,out var rect))return false;
        var name=new System.Text.StringBuilder(256);
        GetClassName(h,name,256);
        if(name.ToString() is "WorkerW" or "Progman" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")return false;
        // RECT stores right and bottom in the last two fields.
        return rect.X<=bounds.Left&&rect.Y<=bounds.Top&&rect.Width>=bounds.Right&&rect.Height>=bounds.Bottom;
    }
    readonly Renderer renderer;
    readonly Motion motion=new();
    readonly Stopwatch watch=Stopwatch.StartNew();
    readonly int[] sizes=[260,330,420];
    nint dc,bitmap,original,bits,timer;
    int preset=1,n;
    Point press,origin;
    float pressedAt;
    bool held,drag,releasing,dpiPending;
    Screen? dragScreen;
    static readonly int[] clicks=[1,2,7,5];
    int clickIndex;
    double next;
    float Now=>(float)watch.Elapsed.TotalSeconds;
    protected override CreateParams CreateParams
    {
        get {var cp=base.CreateParams;cp.ExStyle|=0x80000|8|0x80;return cp;}
    }
    public PetWindow(Renderer renderer)
    {
        this.renderer=renderer;
        motion.Flight=flight;
        Text=typeof(Program).Assembly.GetName().Name!;
        FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false;
        TopMost=true;
        StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None;
        ClientSize=new(330,330);
        dc=CreateCompatibleDC(0);
        timer=CreateWaitableTimerExW(0,0,2,0x1f0003);
        if(timer==0) timer=CreateWaitableTimerExW(0,0,0,0x1f0003);
        DpiChanged+=(_,e)=>
        {
            e.Cancel=true;
            // ResizePet resets flight. Wait until the gesture and edge return finish.
            dpiPending=true;
        };
    }
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        ResizePet(true);
        Frame();
        Application.Idle+=Idle;
    }
    void ResizePet(bool reset)
    {
        dpiPending=false;
        var work=Screen.FromControl(this).WorkingArea;
        int pixels=MulDpi(sizes[preset]);
        int pad=MulDpi(16);
        Bounds=reset?new(work.Right-pixels-pad,work.Bottom-pixels-pad,pixels,pixels):
            new(flight.Position.X+(Width-pixels)/2,flight.Position.Y+(Height-pixels)/2,pixels,pixels);
        dragScreen=null;
        flight.Reset(Location);
        next=0;
    }
    int MulDpi(int value)=>value*DeviceDpi/96;
    void Idle(object? sender,EventArgs args)
    {
        while(!IsDisposed && IsHandleCreated)
        {
            double now=watch.Elapsed.TotalSeconds;
            if(now>=next)
            {
                Frame();
                double interval=1d/motion.Fps;
                next=Math.Max(next+interval,now+interval*.85);
                now=watch.Elapsed.TotalSeconds;
            }
            long due=-(long)Math.Max(1,(next-now)*10000000);
            if(timer==0 || !SetWaitableTimer(timer,ref due,0,0,0,false))
            {
                if(MsgWaitForMultipleObjectsEx(0,ref timer,(uint)Math.Max(1,-due/10000),0x4ff,4)!=0) continue;
                return;
            }
            if(MsgWaitForMultipleObjectsEx(1,ref timer,100,0x4ff,4)!=0) return;
        }
    }
    void Frame()
    {
        if(dpiPending&&!held&&flight.Settled)
        {
            if(Width!=MulDpi(sizes[preset]))ResizePet(false);
            dpiPending=false;
        }
        if(n!=Width)
        {
            n=Width;
            var image=CreateDIBSection(dc,[40,n,-n,0x200001,0,0,0,0,0,0,0],0,out bits,0,0);
            if(image==0) throw new Win32Exception();
            var old=SelectObject(dc,image);
            if(bitmap==0) original=old;
            else DeleteObject(bitmap);
            bitmap=image;
        }
        GetCursorPos(out var mouse);
        var pos=flight.Position;
        float t=Now,dt=Math.Clamp(t-lastFrame,.001f,.08f);
        lastFrame=t;
        var screen=dragScreen??Screen.FromRectangle(new(pos,Size));
        if(t>=check)
        {
            check=t+.5f;
            bool fade=autoFade&&Fullscreen(screen.Bounds);
            if(full!=fade)
            {
                full=fade;
                int style=GetWindowLongW(Handle,-20);
                SetWindowLongW(Handle,-20,full?style|32:style&~32);
            }
        }
        alpha+=((full?.28f:levels[opacity]/100f)-alpha)*(1-MathF.Exp(-dt*9));
        var signal=audio.Sample(dt);
        motion.Music=music?signal:default;
        motion.BeatPhase=audio.Phase;
        motion.Paused=full;
        bool chase=laser||GetAsyncKeyState(18)<0&&GetAsyncKeyState(4)<0;
        if(!held)pos=Advance(t,dt,mouse,chase,full,screen);
        var pose=motion.Step(t,mouse,new(pos.X+n/2,pos.Y+n/2),n,drag);
        renderer.Render(pose,n,bits,n*4);
        Size size=new(n,n);
        Point zero=default;
        uint blend=0x01000000|((uint)MathF.Round(alpha*255)<<16);
        if(!UpdateLayeredWindow(Handle,0,ref pos,ref size,dc,ref zero,0,ref blend,2)) throw new Win32Exception();
    }
    Point Advance(float t,float dt,Point mouse,bool chase,bool pause,Screen screen)
    {
        if(chase&&flight.Side==0)screen=Screen.FromPoint(mouse);
        var p=flight.Move(t,dt,screen.WorkingArea,Width,mouse,chase,pause,motion);
        dragScreen=flight.Side!=0||flight.Airborne?screen:null;
        return p;
    }
    protected override void WndProc(ref Message m)
    {
        const int WM_LBUTTONUP=0x202;
        if(m.Msg!=WM_LBUTTONUP){base.WndProc(ref m);return;}
        // A nested WM_CAPTURECHANGED during default processing must not cancel this up.
        releasing=true;
        try {base.WndProc(ref m);}
        finally {releasing=false;}
    }
    internal Func<Point>? CursorOverride;
    Point ReadCursor()=>CursorOverride!=null?CursorOverride():GetCursorPos(out var p)?p:MousePosition;
    protected override void OnMouseDown(MouseEventArgs e)
    {
        motion.Touch(Now);
        next=0;
        if(e.Button!=MouseButtons.Left)return;
        press=ReadCursor();
        origin=flight.Position;
        dragScreen??=Screen.FromRectangle(new(origin,Size));
        pressedAt=Now;
        Capture=true;
        held=Capture;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if(held)TrackPointer(ReadCursor());
    }
    void TrackPointer(Point p)
    {
        int x=p.X-press.X,y=p.Y-press.Y;
        if(!drag)
        {
            if(Math.Abs(x)+Math.Abs(y)<=MulDpi(4))return;
            drag=true;
            flight.BeginDrag(origin,pressedAt);
        }
        Point location=new(origin.X+x,origin.Y+y);
        // Keep the source monitor across a seam until the pet has crossed it.
        if(!dragScreen!.Bounds.IntersectsWith(new Rectangle(location,Size)))
            dragScreen=Screen.FromRectangle(new(location,Size));
        flight.Track(Now,location);
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if(!releasing&&!Capture&&held)
        {
            if(drag)flight.Reset(flight.Position);
            held=drag=false;
            next=0;
        }
        base.OnMouseCaptureChanged(e);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if(e.Button==MouseButtons.Right){MenuAtCursor();return;}
        if(e.Button!=MouseButtons.Left||!held)return;
        Point mouse=ReadCursor();
        TrackPointer(mouse);
        held=false;
        if(drag)
        {
            drag=false;
            float t=Now;
            motion.Touch(t);
            flight.Release(t,flight.Position,mouse,dragScreen!.Bounds,Width);
        }
        else ClickPet(flight,motion,Now,ref clickIndex);
        // Control.WmMouseUp releases capture in its finally block.
        next=0;
    }
    internal static void ClickPet(Flight flight,Motion motion,float t,ref int index)
    {
        if(flight.Side!=0)flight.ExitPeek(t,motion);
        else
        {
            flight.HoldPosition();
            motion.React(clicks[index++ & 3],t,1.65f);
        }
    }
    void MenuAtCursor()
    {
        var menu=CreatePopupMenu();
        var faces=CreatePopupMenu();
        var dimensions=CreatePopupMenu();
        using var key=Registry.CurrentUser.OpenSubKey(RunKey);
        bool startup=key?.GetValue(typeof(Program).Assembly.GetName().Name!)!=null;
        string[] labels=["默认","开心","惊讶","晕","睡觉","好奇","得意","闪亮星芒","鼓劲冲刺","慵懒半眯"];
        for(int i=0;i<labels.Length;i++) AppendMenu(faces,motion.Selected==i?8:0,10+i,labels[i]);
        for(int i=0;i<3;i++) AppendMenu(dimensions,preset==i?8:0,20+i,$"{"小中大"[i]} {sizes[i]}");
        AppendMenu(menu,16,faces,"切换表情");
        var decorations=CreatePopupMenu();
        AppendMenu(decorations,motion.ShowRibbon?8:0,35,"彩带");
        AppendMenu(decorations,motion.ShowWings?8:0,36,"翼膜");
        AppendMenu(decorations,motion.ShowGoggles?8:0,37,"护目镜");
        AppendMenu(menu,16,decorations,"装饰");
        AppendMenu(menu,motion.Follow?8:0,1,"跟随鼠标");
        AppendMenu(menu,motion.Roam?8:0,5,"\u81ea\u4e3b\u6e38\u8361");
        AppendMenu(menu,motion.AutoSleep?8:0,6,"90 \u79d2\u81ea\u52a8\u4f11\u7720");
        AppendMenu(menu,music?8:0,30,"音乐律动");
        AppendMenu(menu,motion.ShowClock?8:0,31,"全息小时钟");
        AppendMenu(menu,flight.Peek?8:0,32,"边缘躲猫猫");
        AppendMenu(menu,laser?8:0,33,"激光追逐");
        var fade=CreatePopupMenu();
        for(int i=0;i<levels.Length;i++)AppendMenu(fade,i==opacity?8:0,40+i,$"{levels[i]}%");
        AppendMenu(fade,0x800,0,"");
        AppendMenu(fade,autoFade?8:0,34,"全屏自动半透明");
        AppendMenu(menu,16,fade,"透明度");
        AppendMenu(menu,startup?8:0,2,"开机自启");
        AppendMenu(menu,16,dimensions,"窗口大小");
        AppendMenu(menu,0,3,"重置到屏幕右下角");
        AppendMenu(menu,0x800,0,"");
        AppendMenu(menu,0,4,"退出");
        GetCursorPos(out var p);
        SetForegroundWindow(Handle);
        int cmd=TrackPopupMenu(menu,0x102,p.X,p.Y,0,Handle,0);
        DestroyMenu(menu);
        switch(cmd)
        {
            case 30: music=!music;break;
            case 31: motion.ShowClock=!motion.ShowClock;break;
            case 32: flight.Peek=!flight.Peek;break;
            case 33: laser=!laser;break;
            case 34: autoFade=!autoFade;check=0;break;
            case 35: motion.ShowRibbon=!motion.ShowRibbon;break;
            case 37: motion.ShowGoggles=!motion.ShowGoggles;break;
            case 36: motion.ShowWings=!motion.ShowWings;break;
            case >=40 and <=44: opacity=cmd-40;break;
            case 6: motion.AutoSleep=!motion.AutoSleep; break;
            case 5: motion.Roam=!motion.Roam; break;
            case 1: motion.Follow=!motion.Follow; break;
            case 2:
                try
                {
                    using var run=Registry.CurrentUser.CreateSubKey(RunKey);
                    if(startup) run.DeleteValue(typeof(Program).Assembly.GetName().Name!,false);
                    else run.SetValue(typeof(Program).Assembly.GetName().Name!,"\"" + Environment.ProcessPath + "\"");
                }
                catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}
                break;
            case 3: ResizePet(true); break;
            case 4: Close(); break;
            case >=10 and <=19: motion.React(0,Now,0); motion.Selected=cmd-10; break;
            case >=20 and <=22: preset=cmd-20; ResizePet(false); break;
        }
        next=0;
    }
    protected override void Dispose(bool disposing)
    {
        Application.Idle-=Idle;
        if(dc!=0)
        {
            SelectObject(dc,original);
            DeleteObject(bitmap);
            audio.Dispose();
            DeleteDC(dc);
            CloseHandle(timer);
            dc=0;
        }
        base.Dispose(disposing);
    }
}
