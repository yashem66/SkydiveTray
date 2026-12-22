using System;
using System.Linq;
using System.IO;
using System.Threading;
using Map=System.Collections.Generic.Dictionary<string,object>;
using static Util;
static class Diagnostics {
    static void Simulate(){
        var choices=Parse(@"{""AI"":{""type"":""Selector"",""now"":""Proxies"",""all"":[""Proxies""]},""Proxies"":{""type"":""Selector"",""now"":""test A"",""all"":[""test A"",""test B""]},""test A"":{""type"":""AnyTLS"",""udp"":true},""test B"":{""type"":""Shadowsocks"",""udp"":true}}");
        Need(Engine.Resolve(choices,Engine.Choose(choices,"",out _))=="test A","initial");
        choices.D("Proxies")["now"]="test B";
        Need(Engine.Resolve(choices,Engine.Choose(choices,"",out _))=="test B","selection");
        Need(Engine.Choose(choices,"test A",out _)=="test A"&&choices.D("Proxies").S("now")=="test B","pin");
        choices.Remove("test A");
        Need(Engine.Choose(choices,"test A",out bool missing)=="AI"&&missing,"fallback");
        choices.Remove("AI");
        Need(Engine.Choose(choices,"",out _)=="Proxies","replacement");
        const string sample=@"mode: rule
mixed-port: 7897
allow-lan: false
proxies:
- name: test A
  type: socks5
  server: 127.0.0.1
  port: 10000
  udp: true
proxy-groups:
- name: Proxies
  type: select
  proxies: [test A]
rule-providers:
  BaseVoice:
    type: inline
    behavior: domain
    payload: [example.org]
rules:
- RULE-SET,BaseVoice,DIRECT
- MATCH,DIRECT
";
        var v1=new Profile(sample);
        var v2=new Profile(sample.Replace("test A","test B").Replace("10000","10001").Replace("- MATCH,DIRECT","- DOMAIN,example.com,DIRECT\n- MATCH,DIRECT"));
        string c1=v1.Compose("test A"),c2=v2.Compose("Proxies");
        Need(!c2.Contains("test A")&&c2.Contains("test B")&&c2.Contains("BaseVoice")&&v1.Rules.Length+1==v2.Rules.Length,"new subscription");
        Need(!v2.Original("rule").Contains(Tag)&&!v2.Original("rule").Contains("test A"),"restore");
        CoreChild.Validate(c1);CoreChild.Validate(c2);CoreChild.Validate(v2.Original("rule"));
        Console.WriteLine("PASS selector changes, pinned route, removed node, group fallback, new profile, rules, provider, restore");
    }
    public static int Run(string[] args){
#if TEST
        if(args[0]=="--preview"){Tray.RenderMenus();return 0;}
        if(args[0]=="--sim"){Simulate();return 0;}
        if(args[0]=="--cycle"){
            var e=new Engine{Guard=Program.PrepareGuard};var client=new LocalApi();
            var previous=Engine.Selections(client.Proxies());var doc=CurrentFile();
            var before=e.Read(true,false);
            Need(!before.Foreign&&!before.Active&&before.CanStart,"unsafe to start test");
            try{
                if(before.LegacyOn)e.Migrate();else e.Apply();
                var during=e.Read(true,false);
                Need(during.Healthy&&during.Count==859&&during.Leaf==before.Leaf,"active test");
                Console.WriteLine("READY validated routes: "+during.Count+"; active node unchanged: "+(during.Leaf==before.Leaf));
                Thread.Sleep(1900);
            }finally{e.Stop();}
            var current=Engine.Selections(client.Proxies());
            Need(!client.Get("/configs").D("tun").B("enable")&&Routes.Index(Tag)<0&&Routes.Verify(false)>0,"routes not cleared");
            Need(CurrentFile()==doc&&previous.All(x=>current[x.Key]==x.Value),"selectors mismatch");
            Console.WriteLine("RESTORED profile, selectors, TUN off, verified default and no test routes");return 0;
        }
#endif
        if(args[0]!="--check"&&args[0]!="--probe")return 3;
        var api=new LocalApi();
        var cfg=api.Get("/configs");var ps=api.Proxies();var rs=api.Rules();
        var prof=new Profile(CurrentFile());
        var live=cfg.D("tun");
        int skip=live.S("device")==Legacy?2:live.S("device")==Tag?Profile.Prefix:0;
        Console.WriteLine("service OK TUN="+live.B("enable")+" legacy="+(live.S("device")==Legacy)+" nodes="+prof.Nodes.Count+" rules="+rs.Length+" disk="+prof.Rules.Length);
        prof.Matches(cfg,ps,rs.Skip(skip).ToArray());
        string target=Engine.Choose(ps,"",out _);
        string leaf=Engine.Resolve(ps,target);
        var original=prof.Original("rule");var active=prof.Compose(target);
        CoreChild.Validate(original);CoreChild.Validate(active);
        Console.WriteLine("current profile and overlay OK");
        CoreChild.Validate(prof.Compose(leaf));Console.WriteLine("pinned leaf rule OK");
        var state=new Engine().Read(true,false);
        Console.WriteLine("readOnly UI state legacy="+state.LegacyOn+" active="+state.Active+" selectable="+state.NodeCount+" error="+state.Error);
        Need(state.Online&&state.CanTest,"read only test failed");
        if(args[0]=="--probe"){
            var r=Probe.Run(leaf,CancellationToken.None);
            Console.WriteLine("probe "+r.Delay+" "+r.Jitter+" "+r.Ratio+" TLS="+r.TlsOk);return 0;
        }
        CoreChild.Validate(prof.ProbeYaml(leaf,35102,35103,"192.0.2.1"));
        Console.WriteLine("probe configuration OK");
        return 0;
    }
}
