using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

sealed class BrowserTray : ApplicationContext {
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd,int command);

    readonly Workspace workspace;
    readonly EventWaitHandle reopen;
    readonly Func<Process> open;
    readonly NotifyIcon tray=new NotifyIcon();
    readonly ContextMenuStrip menu=new ContextMenuStrip();
    readonly ToolStripMenuItem status=new ToolStripMenuItem{Enabled=false};
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=400};
    readonly MemoryStream source;
    readonly Icon icon;
    Process window;
    bool exiting,disposed;
    DateTime deadline;
    int lastCount=-1;
    internal BrowserTray(Workspace ws,EventWaitHandle again,Func<Process> show,byte[] logo){
        workspace=ws;reopen=again;open=show;
        source=new MemoryStream(logo,false);
        icon=new Icon(source,SystemInformation.SmallIconSize);
        menu.Items.Add("打开工作台",null,(s,e)=>Activate());
        menu.Items.Add(status);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出 Proxy Browser",null,(s,e)=>RequestExit());
        tray.Icon=icon;
        tray.ContextMenuStrip=menu;
        tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)Activate();};
        timer.Tick+=(s,e)=>Tick();
    }
    internal void Start(){
        window=open();
        UpdateCount();
        tray.Visible=true;
        timer.Start();
    }
    void UpdateCount(){
        int count;
        lock(workspace)count=workspace.running.Count;
        if(lastCount==count)return;
        lastCount=count;
        status.Text="运行中的环境 · "+count;
        tray.Text="Proxy Browser · "+count+" 个环境运行中";
    }
    internal void Activate(){
        if(exiting||disposed)return;
        try{
            window.Refresh();
            if(window.HasExited){
                var replacement=open();
                window.Dispose();window=replacement;
                return;
            }
            var handle=window.MainWindowHandle;
            if(handle==IntPtr.Zero)return;
            if(IsIconic(handle))ShowWindowAsync(handle,9); // SW_RESTORE
            SetForegroundWindow(handle);
        }catch(Exception ex){MessageBox.Show(ex.Message,"Proxy Browser · 工作台");}
    }
    bool Busy(){
        return workspace.HasWork||workspace.Checking||Connectivity.Active||workspace.Importing||XrayManager.Active;
    }
    internal void RequestExit(){
        if(exiting||disposed)return;
        if(Busy()){
            MessageBox.Show("请先关闭正在运行的浏览器环境，并等待后台任务结束后再退出。","Proxy Browser",MessageBoxButtons.OK,MessageBoxIcon.Information);
            return;
        }
        exiting=true;
        deadline=DateTime.UtcNow.AddSeconds(8);
        if(window.HasExited){ExitThread();return;}
        try{window.Refresh();window.CloseMainWindow();}
        catch(InvalidOperationException){ /* The workbench closed concurrently. */ }
    }
    void Tick(){
        workspace.Reap();
        workspace.TickHealth(DateTime.UtcNow,!exiting&&!window.HasExited);
        UpdateCount();
        if(exiting){
            if(Busy()){exiting=false;return;}
            if(window.HasExited){timer.Stop();ExitThread();return;}
            if(DateTime.UtcNow>=deadline){
                exiting=false;
                MessageBox.Show("工作台尚未关闭，请检查是否有待处理的窗口。","Proxy Browser");
            }
        }else if(reopen.WaitOne(0))Activate();
    }
    protected override void Dispose(bool disposing){
        if(disposing&&!disposed){
            disposed=true;
            timer.Stop();timer.Dispose();
            tray.Visible=false;tray.Dispose();
            menu.Dispose();icon.Dispose();source.Dispose();
            if(window!=null)window.Dispose();
        }
        base.Dispose(disposing);
    }
}
