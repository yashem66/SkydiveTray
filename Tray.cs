using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;
using static Util;
sealed partial class Tray:IDisposable {
    const string Title="Skydive 网络助手",Reg=@"Software\SkydiveTray",RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    readonly Window win;
    readonly bool dark;
    static string Layout(string name,bool dark){
        var text=Resource(name);if(!dark)return text;
        var colors=new Dictionary<string,string>{{"FFFFFF","202020"},{"F5F5F5","303030"},{"202020","F5F5F5"},{"272727","F6F6F6"},{"434343","E3E3E3"},{"484848","ECECEC"},{"737373","B3B3B3"},{"676767","C6C6C6"},{"717171","B8B8B8"},{"F1F1F1","393939"},{"DEDEDE","484848"},{"E5E5E5","434343"},{"EAEAEA","414141"},{"777777","BBBBBB"}};
        if(name=="QuickMenu.xaml"){
            colors["FFFFFF"]="292929";colors["E5E5E5"]="494949";colors["F1F1F1"]="3B3B3B";
            colors["2375D7"]="428CE4";colors["BEBEBE"]="616161";
        }
        text=System.Text.RegularExpressions.Regex.Replace(text,"#([A-F0-9]{6})",m=>colors.TryGetValue(m.Groups[1].Value,out var val)?"#"+val:m.Value);
        return text.Replace("<ListBox Grid","<ListBox Foreground=\"#EEEEEE\" Grid").Replace("<TextBox Grid","<TextBox Foreground=\"White\" CaretBrush=\"White\" Background=\"#303030\" Grid");
    }
    readonly Engine engine=new Engine();
    Snapshot now=new Snapshot();
    Forms.NotifyIcon icon;
    readonly ContextMenu menu;
    MenuItem Item(string id)=>(MenuItem)menu.FindName(id);
    Drawing.Icon idle,live,attention;
    readonly DispatcherTimer timer=new DispatcherTimer();
    readonly SemaphoreSlim serial=new SemaphoreSlim(1,1);
    readonly CancellationTokenSource quit=new CancellationTokenSource();
    bool busy,polling,closing,listChanging,isTest,preview;
    string job="",problem="";
    Quality result;
    int tick;
    readonly Dictionary<string,Quality> results=new Dictionary<string,Quality>();
    T W<T>(string id) where T:class =>(T)win.FindName(id);
    Button Bn(string id)=>W<Button>(id);
    TextBlock L(string id)=>W<TextBlock>(id);
    static SolidColorBrush ColorOf(string x)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(x));
    static string PathExe=>System.Reflection.Assembly.GetExecutingAssembly().Location;
    static string LoginCmd=>"\""+PathExe+"\" --tray";
    public Tray(bool mock=false,bool? theme=null){
        preview=mock;
        dark=theme??(Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))==0);
        win=(Window)XamlReader.Parse(Layout("Panel.xaml",dark));
        menu=(ContextMenu)XamlReader.Parse(Layout("QuickMenu.xaml",dark));
        using(var stream=typeof(Tray).Assembly.GetManifestResourceStream("tray.ico")){
            var dec=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            var bmp=dec.Frames.OrderBy(x=>Math.Abs(x.PixelWidth-64)).First();
            win.Icon=bmp;W<Image>("AppIcon").Source=bmp;
        }
        engine.Guard=Program.PrepareGuard;
        if(!mock)engine.Pin=Registry.GetValue(@"HKEY_CURRENT_USER\"+Reg,"Node","") as string??"";
        win.Closing+=(o,e)=>{if(!closing){e.Cancel=true;win.Hide();}};
        win.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape){if(SheetOpen())Sheet(false);else win.Hide();e.Handled=true;}};
        W<Grid>("Drag").MouseLeftButtonDown+=(o,e)=>{if(e.LeftButton==MouseButtonState.Pressed)win.DragMove();};
        Bn("HideButton").Click+=(o,e)=>win.Hide();
        Bn("Power").Click+=(o,e)=>Switch();
        Bn("Select").Click+=(o,e)=>Sheet(true);
        Bn("Back").Click+=(o,e)=>Sheet(false);
        Bn("Test").Click+=(o,e)=>Measure();
        Bn("Explain").Click+=(o,e)=>Diagnostics();
        Bn("More").Click+=(o,e)=>OpenMenu(false);
        Bn("More").PreviewMouseLeftButtonDown+=(o,e)=>{if(menu.IsOpen){menu.IsOpen=false;e.Handled=true;}};
        win.IsVisibleChanged+=(o,e)=>{if(!win.IsVisible)menu.IsOpen=false;};
        menu.Closed+=(o,e)=>Bn("More").ClearValue(Control.BackgroundProperty);
        void Bind(string id,Action action){
            Item(id).Click+=(o,e)=>win.Dispatcher.BeginInvoke(DispatcherPriority.Input,action);
        }
        Bind("OpenPanel",Show);
        Bind("Connection",Switch);
        Bind("PickNode",()=>{Show();Sheet(true);});
        Bind("Speed",()=>{Show();Measure();});
        Bind("Check",()=>{Show();Diagnostics();});
        Item("Login").Click+=(o,e)=>ChangeLogin();
        Bind("License",ShowLicenses);
        Bind("Quit",Exit);
        W<TextBox>("Search").TextChanged+=(o,e)=>Filter();
        W<ListBox>("Choices").SelectionChanged+=(o,e)=>Pick();
    }
    Window CreateLicenseWindow(){
        var text=new TextBox{
            Text="Skydive Tray\n"+Resource("MITNC.txt").TrimEnd()+
                 "\n\n\nYamlDotNet · MIT\n\n"+Resource("LICENSE.txt"),
            IsReadOnly=true,IsUndoEnabled=false,TextWrapping=TextWrapping.Wrap,
            FontFamily=new FontFamily("Consolas"),FontSize=14,
            Background=ColorOf(dark?"#202020":"#FFFFFF"),Foreground=win.Foreground,
            Padding=new Thickness(20),BorderThickness=new Thickness(0),
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto
        };
        var dialog=new Window{
            Title="Skydive Tray · 许可协议",Icon=win.Icon,Content=text,
            Width=Math.Min(760,SystemParameters.WorkArea.Width*.9),
            Height=Math.Min(580,SystemParameters.WorkArea.Height*.85),
            WindowStartupLocation=WindowStartupLocation.CenterScreen
        };
        if(win.IsVisible)dialog.Owner=win;
        dialog.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape)dialog.Close();};
        return dialog;
    }
    void ShowLicenses(){CreateLicenseWindow().ShowDialog();}
    static Drawing.Icon Icon(string color){
        using(var ms=typeof(Tray).Assembly.GetManifestResourceStream("tray.ico"))
        using(var source=new Drawing.Icon(ms,32,32))
        using(var bitmap=source.ToBitmap()){
            if(color!=null)using(var g=Drawing.Graphics.FromImage(bitmap)){
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(Drawing.Brushes.White,15,15,17,17);
                using(var b=new Drawing.SolidBrush(Drawing.ColorTranslator.FromHtml(color)))g.FillEllipse(b,17,17,13,13);
            }
            var h=bitmap.GetHicon();
            try{using(var tmp=Drawing.Icon.FromHandle(h))return (Drawing.Icon)tmp.Clone();}finally{DestroyIcon(h);}
        }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr i);
    public void Start(bool hidden,bool handover=false){
        idle=Icon(null);live=Icon("#06BB79");attention=Icon("#F59E0B");
        icon=new Forms.NotifyIcon{Text=Title,Icon=idle,Visible=true};
        icon.MouseClick+=(o,e)=>{
            if(e.Button==Forms.MouseButtons.Right)OpenMenu(true);
            else if(e.Button==Forms.MouseButtons.Left){if(win.IsVisible&&win.IsActive)win.Hide();else Show();}
        };
        timer.Interval=TimeSpan.FromSeconds(3);timer.Tick+=(o,e)=>{if(win.IsVisible||engine.Desired||now.Active||++tick%5==0)Poll();};timer.Start();
        if(handover)Work("正在开启",()=>{
            var state=engine.Read(true,false);
            if(state.LegacyOn)engine.Migrate();else engine.Apply();
        });
        else if(!hidden)Show();else Poll();
    }
    void PrepareMenu(bool fromTray){
        // The panel already shows network actions. Keep its overflow menu compact.
        foreach(string id in new[]{"OpenPanel","Connection","PickNode","Speed","Check","ActionDivider"})
            ((FrameworkElement)menu.FindName(id)).Visibility=fromTray?Visibility.Visible:Visibility.Collapsed;
        var login=Item("Login");
        try{login.IsChecked=!preview&&LoginEnabled();login.IsEnabled=true;}
        catch{login.IsChecked=false;login.IsEnabled=false;}
        UpdateMenu();
        if(fromTray){
            menu.PlacementTarget=null;menu.Placement=PlacementMode.MousePoint;
        }else{
            Bn("More").Background=ColorOf(dark?"#393939":"#F1F1F1");
            menu.PlacementTarget=Bn("More");
            menu.Placement=PlacementMode.Custom;
            menu.CustomPopupPlacementCallback=(popup,button,offset)=>new[]{
                new CustomPopupPlacement(new Point(button.Width-popup.Width+39,button.Height-6),PopupPrimaryAxis.Horizontal),
                new CustomPopupPlacement(new Point(button.Width-popup.Width+39,10-popup.Height),PopupPrimaryAxis.Horizontal)
            };
        }
    }
    void UpdateMenu(){
        Item("Connection").Header=now.LegacyOn?"切换到新版":now.Active||engine.Desired?"关闭实时连接":now.CanStart?"开启实时连接":"重新检查";
        Item("Connection").IsEnabled=!busy&&!isTest;
        Item("Speed").IsEnabled=Bn("Test").IsEnabled;
        Item("PickNode").IsEnabled=Bn("Select").IsEnabled;
        Item("Quit").IsEnabled=!busy;
        Item("Quit").Header=now.Active||engine.Desired?"退出并恢复网络":"退出网络助手";
    }
    void OpenMenu(bool fromTray){
        if(closing)return;
        if(menu.IsOpen){menu.IsOpen=false;return;}
        PrepareMenu(fromTray);
        menu.IsOpen=true;
    }
    public void Show(){
        if(closing)return;
        var rect=Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
        if(!win.IsVisible){win.Opacity=0;win.Show();}
        var dpi=VisualTreeHelper.GetDpi(win);
        win.Left=(rect.Right-14)/dpi.DpiScaleX-win.Width;
        win.Top=Math.Max(rect.Top/dpi.DpiScaleY,(rect.Bottom-14)/dpi.DpiScaleY-win.Height);
        win.Opacity=1;win.Activate();win.Topmost=true;win.Topmost=false;
        Poll();
    }
    public void RestoreFromSignal(){
        if(!closing&&!busy&&(now.Active||engine.Desired))Work("正在恢复",engine.Stop);
    }
    static bool LoginEnabled()=>string.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\"+RunKey,"SkydiveTray","") as string,LoginCmd,StringComparison.OrdinalIgnoreCase);
    void ChangeLogin(){
        if(preview)return;
        try{
            using(var key=Registry.CurrentUser.CreateSubKey(RunKey)){
                if(LoginEnabled())key.DeleteValue("SkydiveTray",false);
                else key.SetValue("SkydiveTray",LoginCmd);
                Item("Login").IsChecked=LoginEnabled();
            }
        }catch{menu.IsOpen=false;Alert("Windows 未允许修改登录启动项。");}
    }
    void Alert(string message){
        if(preview)return;
        if(win.IsVisible)MessageBox.Show(win,message,Title,MessageBoxButton.OK,MessageBoxImage.Information);
        else icon?.ShowBalloonTip(5000,Title,message,Forms.ToolTipIcon.Info);
    }
    bool Ask(string s)=>MessageBox.Show(s,Title,MessageBoxButton.OKCancel,MessageBoxImage.Question)==MessageBoxResult.OK;
    static string Display(string n){
        if(string.IsNullOrEmpty(n))return "暂无可用节点";
        return n.Length>=5&&char.IsSurrogatePair(n,0)&&char.IsSurrogatePair(n,2)&&n[4]==' '?n.Substring(5):n;
    }
    bool SheetOpen()=>W<Border>("Sheet").Visibility==Visibility.Visible;
    void Sheet(bool show){
        W<Border>("Sheet").Visibility=show?Visibility.Visible:Visibility.Collapsed;
        if(show){W<TextBox>("Search").Text="";Filter();W<TextBox>("Search").Focus();}
    }
    sealed class Node {
        public string Name,Label;
        public override string ToString()=>Label;
    }
    void Filter(){
        listChanging=true;
        try{
            string q=W<TextBox>("Search").Text.Trim();
            W<TextBlock>("Watermark").Visibility=q==""?Visibility.Visible:Visibility.Hidden;
            var list=new List<Node>{new Node{Name="",Label="跟随 Clash 分组（推荐）"}};
            foreach(string n in now.Names){
                if(q.Length>0&&n.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)<0)continue;
                var label=Display(n);
                if(results.TryGetValue(n,out var z))label+="  ·  "+z.Delay+" ms";
                list.Add(new Node{Name=n,Label=label});
            }
            var box=W<ListBox>("Choices");box.ItemsSource=list;box.SelectedItem=list.FirstOrDefault(i=>i.Name==now.Pin);
            if(q.Length==0&&box.SelectedItem!=null)box.ScrollIntoView(box.SelectedItem);
        }finally{listChanging=false;}
    }
    void Pick(){
        if(listChanging||busy||isTest)return;
        var node=W<ListBox>("Choices").SelectedItem as Node;
        if(node==null||node.Name==now.Pin)return;
        if(now.LegacyOn){Alert("请先完成旧开关切换。");Filter();return;}
        if(now.Active&&!Ask("切换节点会短暂重载网络，正在进行的通话可能中断。继续切换吗？")){Filter();return;}
        Sheet(false);Work("正在选择节点",()=>{
            engine.Change(node.Name);
            using(var key=Registry.CurrentUser.CreateSubKey(Reg))key.SetValue("Node",node.Name);
        });
    }
    void Switch(){
        if(busy||closing||isTest)return;
        if(now.LegacyOn){
            if(!Ask("旧开关正在工作。切换会通知旧窗口恢复原配置，然后由新版接管，连接可能短暂中断。现在切换吗？"))return;
            Work("正在切换到新版",engine.Migrate);return;
        }
        if(now.Active||engine.Desired){Work("正在恢复",engine.Stop);return;}
        if(!now.CanStart){Poll();return;}
        Work("正在开启",engine.Apply);
    }
    async void Work(string name,Action task){
        if(busy||closing)return;
        busy=true;job=name;problem="";Paint();await serial.WaitAsync();
        try{await Task.Run(task);}
        catch(Exception ex){problem=Explain(ex);}
        finally{serial.Release();busy=false;job="";Poll();Paint();}
        if(problem!="")Alert(problem);
    }
    async void Poll(){
        if(polling||busy||closing)return;
        polling=true;bool visible=win.IsVisible;
        await serial.WaitAsync();
        try{
            var snap=await Task.Run(()=>engine.Read(visible));
            bool was=now.Healthy;
            bool changed=now.Leaf!=snap.Leaf;
            var inventory=!now.Names.SequenceEqual(snap.Names);
            now=snap;
            if(changed)result=results.TryGetValue(now.Leaf,out var z)?z:null;
            if(inventory&&SheetOpen())Filter();
            if(was&&!now.Healthy&&!now.Waiting&&now.Error!=""&&!win.IsVisible)Alert(now.Error);
            Paint();
        }catch(Exception ex){problem=Explain(ex);Paint();}
        finally{serial.Release();polling=false;}
    }
    void Paint(){
        bool old=now.LegacyOn,on=now.Healthy;
        bool error=!string.IsNullOrEmpty(now.Error)||now.Foreign;
        string state=busy?job:old?"旧版已开启":now.Waiting?"同步订阅中":error?(now.Active?"需要恢复":"等待就绪"):on?"已开启":now.Online?"未开启":"检查中";
        bool enabled=on||old||now.Active;
        L("State").Text=enabled?"已开启":"已关闭";
        Bn("Power").Tag=enabled?"On":"Off";
        Bn("Power").Background=ColorOf(error?"#A86B38":on||old?dark?"#428CE4":"#222222":dark?"#565656":"#C5C5C5");
        string action=old?"切换到新版":now.Active||engine.Desired?"停用并恢复":now.CanStart?"开启 Skydive 网络":"重新检查";
        Bn("Power").ToolTip=action;Bn("Power").IsEnabled=!busy&&!isTest;
        L("Policy").Text=now.Pin==""||now.Missing?"代理节点  ·  跟随 "+(now.Group==""?"Clash":now.Group):"代理节点  ·  自选";
        L("Node").Text=Display(now.Leaf);L("Node").ToolTip=now.Leaf;
        Bn("Select").IsEnabled=now.Names.Length>0&&!busy&&!isTest;
        Bn("Test").IsEnabled=now.CanTest&&!busy&&!isTest;
        Bn("Test").Content=isTest?"测速中…":result==null?"开始测速":"重新测速";
        L("Delay").Text=isTest?"…":result?.Delay??"—";L("Jitter").Text=isTest?"…":result?.Jitter??"—";L("Receive").Text=isTest?"…":result?.Ratio??"—";
        W<System.Windows.Shapes.Ellipse>("Dot").Fill=ColorOf(now.Online?"#0B9D7A":"#D8802A");
        L("Service").Text=now.Online?"Clash 已连接":"Clash 未连接";
        L("TestTime").Text=isTest?"":result?.Time??"";
        if(icon!=null){
            var ic=error?attention:(on||old)?live:idle;
            if(icon.Icon!=ic)icon.Icon=ic;
            string tip=Title+" · "+state;if(icon.Text!=tip)icon.Text=tip;
        }
        if(menu.IsOpen)UpdateMenu();
    }
    async void Measure(){
        if(isTest||busy||!now.CanTest)return;
        isTest=true;problem="";string current=now.Leaf;Paint();
        try{
            var m=await Task.Run(()=>Probe.Run(current,quit.Token));results[current]=m;
            if(now.Leaf==current)result=m;
        }catch(Exception ex){if(!closing)Alert(Explain(ex));}
        finally{isTest=false;if(!closing)Paint();}
    }
    void Diagnostics(){
        var s=now;
        var f=string.Join("\n",new[]{
            "Clash Verge　"+(s.Online?"服务已连接，端口 "+s.Port:"暂未连接"),
            "可选 UDP 节点　"+s.NodeCount,
            "当前路径　"+(s.Pin==""||s.Missing?s.Group+" → ":"专用 → ")+Display(s.Leaf),
            "实时路由　"+(s.Healthy?s.Count+" 个目标已核验":s.LegacyOn?"由旧版管理":"未启用"),
            "实际流量　"+(s.TwoWay?"UDP 3478 已双向收发":s.HasPackets?"正在等待回包":"本次采样未见双向 UDP"),
            problem!=""?problem:s.Note!=""?s.Note:s.Message,
            "",
            "仅在使用 Skydive 时才需要出现双向流量。UDP 依目标地址识别，其他使用同一服务的程序也可能受影响。",
            "测速使用公开 STUN 和 chatgpt.com，显示 10 次探测的中位延迟、相邻时间差均值和回包数。"
        });Alert(f);
    }
    async void Exit(){
        if(busy||closing)return;
        closing=true;timer.Stop();quit.Cancel();
        await serial.WaitAsync();
        try{
            if(engine.Desired||now.Active)await Task.Run(()=>engine.Stop());
        }catch(Exception ex){closing=false;timer.Start();Alert(Explain(ex));return;}
        finally{serial.Release();}
        win.Close();Application.Current.Shutdown();
    }
    public void Dispose(){timer.Stop();quit.Cancel();menu.IsOpen=false;if(icon!=null){icon.Visible=false;icon.Dispose();}idle?.Dispose();live?.Dispose();attention?.Dispose();}
}
