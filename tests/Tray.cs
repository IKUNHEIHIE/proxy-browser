using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

partial class App {
    [StructLayout(LayoutKind.Sequential)]
    struct IconId {public int size;public IntPtr hwnd;public uint id;public Guid guid;}
    [StructLayout(LayoutKind.Sequential)]
    struct Rect {public int left,top,right,bottom;}
    delegate bool WindowCallback(IntPtr window,IntPtr state);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowCallback callback,IntPtr state);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out int pid);
    [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref IconId id,out Rect bounds);
    public static bool Registered(int owner){
        bool found=false;
        EnumWindows((handle,data)=>{
            int pid;
            GetWindowThreadProcessId(handle,out pid);
            if(pid==owner){
                for(uint i=0;i<4;i++){
                    var key=new IconId{size=Marshal.SizeOf(typeof(IconId)),hwnd=handle,id=i};
                    Rect rect;
                    if(Shell_NotifyIconGetRect(ref key,out rect)>=0){found=true;return false;}
                }
            }
            return true;
        },IntPtr.Zero);
        return found;
    }
    public static int TestTray(){
        var path=Path.GetFullPath(@".work\tray-"+Guid.NewGuid().ToString("N"));
        ws=new Workspace(path);
        LoadUI();
        listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        address="127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port;
        new Thread(Listen){IsBackground=true}.Start();
        Application.EnableVisualStyles();
        int opened=0,step=0,ticks=0,pid=Process.GetCurrentProcess().Id;
        Process display=null;
        using(var again=new AutoResetEvent(false))
        using(var context=new BrowserTray(ws,again,()=>{opened++;return display=Show();},Asset("proxy-browser.ico")))
        using(var timer=new System.Windows.Forms.Timer{Interval=200}){
            context.Start();
            timer.Tick+=(sender,e)=>{
                if(++ticks>120){
                    Console.WriteLine("Tray timeout at step "+step);
                    if(!display.HasExited)display.CloseMainWindow();
                    context.ExitThread();
                    return;
                }
                display.Refresh();
                if(step==0&&display.MainWindowTitle.Contains("Proxy Browser")&&Registered(pid)){
                    Console.WriteLine("PASS Windows shell registered tray icon and workbench title");
                    again.Set();step=1;ticks=0;
                }else if(step==1&&ticks>5&&opened==1){
                    Console.WriteLine("PASS activation reuses the running workbench");
                    display.CloseMainWindow();step=2;
                }else if(step==2&&display.HasExited&&Registered(pid)){
                    Console.WriteLine("PASS tray remains after workbench closes");
                    context.Activate();step=3;
                }else if(step==3&&opened==2&&display.MainWindowTitle.Contains("Proxy Browser")){
                    Console.WriteLine("PASS workbench reopened from tray");
                    step=4;context.RequestExit();
                }
            };
            timer.Start();
            Application.Run(context);
        }
        listener.Stop();
        if(step!=4||Registered(pid))return 1;
        Console.WriteLine("PASS exit removed tray icon");
        return 0;
    }
}
class TrayTest {
    [STAThread] public static int Main(string[] args){
        if(args.Length==1)return App.Registered(Int32.Parse(args[0]))?0:1;
        return App.TestTray();
    }
}
