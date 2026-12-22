using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Map=System.Collections.Generic.Dictionary<string,object>;
using static Util;

sealed class Snapshot {
    public bool Online,LegacyOn,Active,Foreign,Waiting,Healthy,CanStart,CanTest,TwoWay,HasPackets,Missing;
    public string[] Names=Array.Empty<string>();
    public string Leaf="",Group="",Pin="",Error="",Note="";
    public int Count,Port,NodeCount;
    public string Message {
        get {
            if(!string.IsNullOrEmpty(Error))return Error;
            if(LegacyOn)return "旧开关仍在运行。切换时会短暂中断连接。";
            if(Foreign)return "Clash 已有其他 TUN。请先在 Clash 中关闭。";
            if(Waiting)return "正在等待 Clash 完成订阅重载…";
            if(Active&&TwoWay)return "已观察到实时 UDP 双向流量";
            if(Active&&HasPackets)return "实时连接已发起，正在等待回包";
            if(Active)return "已就绪，可以打开 Skydive";
            return "开启后，仅为实时服务地址添加路由";
        }
    }
}
sealed class Engine {
    LocalApi api;
    internal bool Desired;
    internal string Pin="";
    internal string Warning="";
    int defaultIndex;
    DateTime waitSince=DateTime.MinValue;
    string sessionTarget="";
    long appliedStamp;
    int errors,retryCount;
    public Action Guard;
    public static string Follow(Map ps){
        foreach(var label in new[]{"AI","Proxies","Proxy","PROXY"})if(ps.D(label)?.A("all").Length>0)return label;
        var g=ps.Keys.Where(k=>ps.D(k)?.A("all").Length>0).ToList();
        foreach(var n in g){
            var x=n.Trim().ToLowerInvariant();
            if(x.EndsWith(" ai")||x.EndsWith(" proxies")||x.EndsWith("节点选择"))return n;
        }
        return "";
    }
    public static string Resolve(Map ps,string group){
        var seen=new HashSet<string>();
        for(int i=0;i<16&&ps.ContainsKey(group)&&seen.Add(group);i++){
            string n=ps.D(group).S("now");
            if(n=="")return group;
            group=n;
        }
        return "";
    }
    static bool Eligible(Map ps,string n){
        var p=ps.D(n);return p!=null&&p.A("all").Length==0&&p.B("udp")&&
            !new[]{"direct","reject","rejectdrop","pass","passrule","compatible","dns","bypass"}.Contains(p.S("type").ToLowerInvariant())&&
            n.IndexOfAny(new[]{',','\r','\n'})<0;
    }
    public static string Choose(Map ps,string pin,out bool fallback){
        fallback=pin!=""&&!Eligible(ps,pin);
        string target=pin!=""&&!fallback?pin:Follow(ps);
        Need(target!="","未找到 AI 或 Proxies 分组，请手动选择节点。");
        Need(Eligible(ps,Resolve(ps,target)),"当前节点不支持 UDP，请选择可用的代理节点。");
        return target;
    }
    static bool Old(Map t){return t.S("device")==Legacy;}
    static bool Owned(Map t){return t.S("device")==Tag;}
    static bool Mark(Map[] r){
        return r.Length>=Profile.Prefix&&r[0].S("payload").Contains(Tag)&&r[1].S("proxy")=="REJECT"
            &&r[2].S("payload").IndexOf("Skydive.exe",StringComparison.OrdinalIgnoreCase)>=0;
    }
    static void VerifyTun(Map t,bool enabled){
        Need(Owned(t)&&t.B("enable")==enabled&&t.B("auto-route")&&t.Item("auto-detect-interface") is bool&&!t.B("auto-detect-interface")
             &&!t.B("strict-route")&&!t.B("auto-redirect")&&t.S("dns-mode")=="disabled"
             &&t.A("dns-hijack").Length==0&&t.A("inet6-address").Length==0&&t.A("inet4-route-address").Length==0&&t.A("inet6-route-address").Length==0
             &&t.Strings("route-address").Count()==Nets.Length&&new HashSet<string>(Nets).SetEquals(t.Strings("route-address")),
             "临时网卡设置变化，正在保护原网络。");
    }
    internal static Dictionary<string,string> Selections(Map ps){
        return ps.Where(v=>ps.D(v.Key).S("type")=="Selector"&&ps.D(v.Key).S("now")!="").ToDictionary(v=>v.Key,v=>ps.D(v.Key).S("now"));
    }
    // Take the snapshot immediately before each reload, including the shutdown reload.
    static void Load(LocalApi local,string yaml,Profile doc){
        var before=Selections(local.Proxies());
        Need(CurrentFile()==doc.Raw,"订阅正在更新，请稍后重试。");
        local.Reload(yaml);
        var after=local.Proxies();
        foreach(var prior in before){
            var current=after.D(prior.Key);
            if(current==null||current.S("now")==prior.Value||!current.Strings("all").Contains(prior.Value))continue;
            if(CurrentFile()!=doc.Raw)break;
            local.Select(prior.Key,prior.Value);
        }
    }
    public static void Restore(LocalApi local){
        var cfg=local.Get("/configs");var t=cfg.D("tun");
        if(!Owned(t))return;
        if(t.B("enable"))local.Enable(false);
        for(int n=0;n<20&&Routes.Index(Tag)>0;n++)Thread.Sleep(120);
        Need(Routes.Index(Tag)<0,"临时网卡仍在关闭中，请重试。");
        cfg=local.Get("/configs");if(!Owned(cfg.D("tun")))return;
        Need(Mark(local.Rules()),"临时路由已停用。规则已改变，请在 Clash 中重载订阅。");
        var newest=new Profile(CurrentFile());
        var plain=newest.Original(cfg.S("mode"));
        CoreChild.Validate(plain);
        if(!Owned(local.Get("/configs").D("tun")))return;
        Load(local,plain,newest);
        Need(!Owned(local.Get("/configs").D("tun"))&&!Mark(local.Rules()),"请在 Clash 中重载当前订阅。");
    }
    public static void WaitRestore(LocalApi local){
        for(int n=0;;n++)try{Restore(local);return;}catch{if(n>=2)throw;Thread.Sleep(500);}
    }
    static void DefaultSafety(Map cfg){
        Need(cfg.S("mode")=="rule","请在 Clash 中选择规则模式。");
        Need(!cfg.B("allow-lan")&&cfg.S("mixed-port")!="0","请使用本机混合代理端口，并关闭局域网共享。");
    }
    static void PreserveFinal(Map ps,Map[] rows){
        if(rows.Length==0)return;
        string last=rows.Last().S("proxy");
        if(last.EndsWith("final",StringComparison.OrdinalIgnoreCase))
            Need(Resolve(ps,last)=="DIRECT","请保留 Clash 的 Final → DIRECT，避免影响内网。");
    }
    public void Apply(){
        var local=api=new LocalApi();var cfg=local.Get("/configs");
        DefaultSafety(cfg);
        var t=cfg.D("tun");
        Need(!t.B("enable")&&!Old(t)&&!Owned(t),"已有 TUN 在运行，请先关闭。");
        Need(Routes.Index(Legacy)<0,"旧开关还在恢复，请稍后再试。");
        int baseline=Routes.Verify(false);
        var ps=local.Proxies();var rr=local.Rules();
        var doc=new Profile(CurrentFile());
        doc.Matches(cfg,ps,rr);
        PreserveFinal(ps,rr);
        var use=Choose(ps,Pin,out var missing);
        string original=doc.Original("rule"),active=doc.Compose(use);
        CoreChild.Validate(original);CoreChild.Validate(active);
        Guard?.Invoke();
        DefaultSafety(local.Get("/configs"));
        Need(!local.Get("/configs").D("tun").B("enable")&&Routes.Verify(false)==baseline,"启用期间网络发生变化。");
        Need(Choose(local.Proxies(),Pin,out _)==use,"所选策略已变化，请重试。");
        try{
            Load(local,active,doc);
            VerifyTun(local.Get("/configs").D("tun"),false);
            var added=local.Rules();
            Need(Mark(added)&&added[0].S("proxy")==use&&added[2].S("proxy")==use&&added.Length==rr.Length+Profile.Prefix,
                 "新规则未正确加载。");
            for(int i=0;i<rr.Length;i++){
                var a=added[i+Profile.Prefix];var b=rr[i];
                Need(a.S("type")==b.S("type")&&a.S("payload")==b.S("payload")&&a.S("proxy")==b.S("proxy"),"Clash 规则变化，已取消。");
            }
            Need(CurrentFile()==doc.Raw,"订阅正在更新。");
            local.Enable(true);
            VerifyTun(local.Get("/configs").D("tun"),true);
            for(int k=0;;k++)try{Routes.Verify(true,baseline);break;}catch(Hint){if(k>=16)throw;Thread.Sleep(140);}
            sessionTarget=use;defaultIndex=baseline;Desired=true;waitSince=DateTime.MinValue;appliedStamp=Stamp();errors=0;retryCount=0;
            Warning=missing?"专用节点已下线，已跟随 "+use+"。":"";
        }catch{Desired=false;WaitRestore(local);throw;}
    }
    public void Stop(){
        Desired=false;waitSince=DateTime.MinValue;Warning="";retryCount=0;
        var local=api=new LocalApi();
        WaitRestore(local);defaultIndex=0;sessionTarget="";
    }
    public void Migrate(){
        // Only after explicit confirmation. Do not write into the previous tool's session.
        using(var ev=EventWaitHandle.OpenExisting(@"Local\SkydiveVoice22_UserStop_v1"))ev.Set();
        var local=api=new LocalApi();
        for(int i=0;i<50;i++){
            Thread.Sleep(250);
            var t=local.Get("/configs").D("tun");
            if(!Old(t)&&!t.B("enable")&&Routes.Index(Legacy)<0){Apply();return;}
        }
        throw new Hint("请先在旧窗口按回车，恢复后再开启。");
    }
    public void Change(string key){
        string last=Pin;if(key==last)return;
        var local=api=new LocalApi();
        var ps=local.Proxies();
        Choose(ps,key,out var missing);
        Need(!missing,"节点已不在订阅中，请重新选择。");
        if(Desired&&Owned(local.Get("/configs").D("tun"))){
            Stop();Pin=key;
            try{Apply();}
            catch{Pin=last;throw;}
        }else Pin=key;
        Warning="";
    }
    public Snapshot Read(bool detail,bool reap=true){
        var o=new Snapshot{Pin=Pin};
        try{
            var local=api??(api=new LocalApi());
            var cfg=local.Get("/configs");var t=cfg.D("tun");
            var ps=local.Proxies();
            o.Online=true;o.Port=Convert.ToInt32(cfg.Item("mixed-port"));
            o.LegacyOn=Old(t);
            o.Foreign=t.B("enable")&&!Owned(t)&&!o.LegacyOn;
            o.Active=Owned(t);
            o.Names=ps.Keys.Where(n=>Eligible(ps,n)).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
            o.NodeCount=o.Names.Length;
            try{
                o.Group=Choose(ps,Pin,out o.Missing);o.Leaf=Resolve(ps,o.Group);o.CanTest=true;
                DefaultSafety(cfg);o.CanStart=!o.Foreign;
            }catch(Hint hint){o.Error=hint.Message;}
            if(o.LegacyOn||o.Foreign){Desired=false;errors=0;return o;}
            if(o.Active){
                if(!Desired&&sessionTarget==""){
                    o.Error="发现未恢复的临时开关，请点击关闭。";return o;
                }
                try{
                    if(reap&&Desired)Guard?.Invoke();
                    DefaultSafety(cfg);
                    VerifyTun(t,true);
                    Routes.Verify(true,defaultIndex);
                    Need(o.CanTest,"请在 Clash 中选择可用的 UDP 节点。");
                }catch(Hint bad){
                    if(!reap)throw;
                    Stop();o.Active=false;o.Error=bad.Message;return o;
                }
                if(reap&&Desired&&Stamp()!=appliedStamp){
                    if(waitSince==DateTime.MinValue)waitSince=DateTime.UtcNow;
                    if((DateTime.UtcNow-waitSince).TotalSeconds>=5){
                        new Profile(CurrentFile());
                        // The client sometimes updates the generated file before replacing its running rules.
                        if(Owned(local.Get("/configs").D("tun"))){ Stop(); Apply();return Read(detail,false); }
                    }
                }else waitSince=DateTime.MinValue;
                if(reap&&Desired&&o.Group!=sessionTarget){ Stop();Apply();return Read(detail,false); }
                o.Healthy=true;o.Count=Known.Count;
                if(detail){
                    foreach(Map x in local.Get("/connections").A("connections")){
                        var m=x.D("metadata");
                        if(!string.Equals(m.S("type"),"tun",StringComparison.OrdinalIgnoreCase)||m.S("destinationPort")!="3478"||m.S("network")!="udp")continue;
                        if(!IPAddress.TryParse(m.S("destinationIP"),out var ip)||ip.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork||!Known.Contains(Addr(ip)))continue;
                        o.HasPackets=true;
                        if(Convert.ToInt64(x.Item("upload"))>0&&Convert.ToInt64(x.Item("download"))>0)o.TwoWay=true;
                    }
                }
            }else if(Desired&&reap){
                o.Waiting=true;
                if(waitSince==DateTime.MinValue)waitSince=DateTime.UtcNow;
                if((DateTime.UtcNow-waitSince).TotalSeconds>=5){
                    try{
                        Desired=false;Apply();return Read(detail,false);
                    }catch{
                        // A subscription may replace its YAML and running groups in separate steps.
                        if(++retryCount>=3||local.Get("/configs").D("tun").B("enable"))throw;
                        waitSince=DateTime.UtcNow;Desired=true;
                    }
                }
            }
            o.Note=o.Missing?"原节点已移除，自动跟随 "+o.Group:Warning;
            errors=0;
        }catch(Exception err){
            api=null;o.Error=Explain(err);
            if(++errors>=3&&Desired&&reap){
                try{Stop();o.Active=false;}catch{o.Error="请检查 Clash 服务，恢复后点击关闭。";}
            }
        }
        return o;
    }
}
