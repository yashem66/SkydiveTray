using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Linq;
using System.Windows;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using static Util;
[assembly:AssemblyTitle("Skydive 网络助手")]
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly:AssemblyDescription("本地 Clash Verge 实时连接开关")]
[assembly:AssemblyProduct("Skydive Tray")]
[assembly:AssemblyCopyright("Copyright (c) 2026 yashem66")]
[assembly:AssemblyMetadata("SPDX-License-Identifier","LicenseRef-MITNC-1.0")]
[assembly:AssemblyVersion("1.0.3.0")]
static class Program {
    [STAThread] public static int Main(string[] args){
        AppDomain.CurrentDomain.AssemblyResolve+=(sender,e)=>{
            if(new AssemblyName(e.Name).Name!="YamlDotNet")return null;
            using(var r=Assembly.GetExecutingAssembly().GetManifestResourceStream("YamlDotNet.dll"))
            using(var b=new MemoryStream()){r.CopyTo(b);return Assembly.Load(b.ToArray());}
        };
        try{return Run(args);}catch(Exception x){
            if(args.Length>0){Console.WriteLine(Explain(x)+" "+x.StackTrace);return 2;}
            System.Windows.MessageBox.Show(Explain(x),"Skydive 网络助手");return 1;
        }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]static int Run(string[] args){
        if(args.Length>0&&args[0]=="--guard"){
            using(var parent=Process.GetProcessById(int.Parse(args[1])))
            using(var ready=EventWaitHandle.OpenExisting(Gate+args[1])){
                if(parent.StartTime.ToUniversalTime().Ticks!=long.Parse(args[2]))return 2;
                ready.Set();parent.WaitForExit();
                using(var mutex=new Mutex(false,Instance)){
                    bool locked;
                    try{locked=mutex.WaitOne(4000);}catch(AbandonedMutexException){locked=true;}
                    if(locked)try{
                        var local=new LocalApi();
                        if(local.Get("/configs").D("tun").S("device")==Tag)Engine.WaitRestore(local);
                    }finally{mutex.ReleaseMutex();}
                }
            }
            return 0;
        }
        if(args.Length>0&&args[0]=="--disconnect"){
            using(var sig=EventWaitHandle.OpenExisting(Instance+"Stop"))sig.Set();return 0;
        }
        if(args.Length>0&&args[0]!="--tray"&&args[0]!="--handover"){
            Console.OutputEncoding=new UTF8Encoding(false);
            return Diagnostics.Run(args);
        }
        bool created;
        using(var one=new Mutex(true,Instance,out created))
        using(var open=new EventWaitHandle(false,EventResetMode.AutoReset,Instance+"Open")){
            if(!created){if(args.Length==0)open.Set();return 0;}
            try{
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                using(var ui=new Tray()){
                    var reg=ThreadPool.RegisterWaitForSingleObject(open,(o,expired)=>app.Dispatcher.BeginInvoke(new Action(ui.Show)),null,Timeout.Infinite,false);
                    using(var stop=new EventWaitHandle(false,EventResetMode.AutoReset,Instance+"Stop")){
                        var off=ThreadPool.RegisterWaitForSingleObject(stop,(o,expired)=>app.Dispatcher.BeginInvoke(new Action(ui.RestoreFromSignal)),null,Timeout.Infinite,false);
                        // Poll awaits a background read. Start it under WPF's dispatcher context,
                        // including when no window is shown at sign-in.
                        app.Startup+=(sender,ev)=>ui.Start(args.Length>0,args.Contains("--handover"));
                        app.Run();reg.Unregister(null);off.Unregister(null);
                    }
                }
            }finally{one.ReleaseMutex();}
        }
        return 0;
    }
    const string Instance=@"Local\SkydiveTray_1",Gate=@"Local\SkydiveTray_Ready_";
    static Process helper;
    public static void PrepareGuard(){
        if(helper!=null&&!helper.HasExited)return;
        using(var proc=Process.GetCurrentProcess())
        using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,Gate+proc.Id)){
            helper=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"--guard "+proc.Id+" "+proc.StartTime.ToUniversalTime().Ticks){UseShellExecute=false,CreateNoWindow=true});
            Need(ready.WaitOne(6000)&&!helper.HasExited,"无法启动后备恢复进程，未开启。");
        }
    }
}
