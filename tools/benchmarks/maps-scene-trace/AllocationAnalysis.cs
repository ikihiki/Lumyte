using System.Text.Json;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Etlx;

internal static class AllocationAnalysis
{
    internal static void Run(TraceLog log, string input, string output)
    {
        var inventory = new Dictionary<string,long>();
        var examples = new Dictionary<string,Dictionary<string,string?>>();
        var owners = new Dictionary<long, Owner>();
        var slots = new Dictionary<long, Slot>();
        var results = new Dictionary<string, Phase>();
        string phase = "outside", frame = "outside";

        long requests = 0, ownedEvents = 0, unownedEvents = 0;
        foreach (TraceEvent ev in log.Events)
        {
            string eventKey=ev.ProviderName+"/"+ev.EventName;
            inventory[eventKey]=inventory.GetValueOrDefault(eventKey)+1;
            if(ev.ProviderName.Contains("Allocation") && !examples.ContainsKey(eventKey))examples[eventKey]=ev.PayloadNames.ToDictionary(n=>n,n=>ev.PayloadByName(n)?.ToString());
            if (ev.ProviderName == "Lumyte-Maps-Scene-Profiling")
            {
                if(ev.EventName == "FrameBegin")
                {
                    phase = ev.PayloadByName("phase")!.ToString()!;
                    frame = phase + ":" + ev.PayloadByName("index");

                    Get(results,phase).Frames++;
                }
                else if(ev.EventName == "FrameEnd") { phase = "outside"; frame = "outside"; }
                continue;
            }
            if(ev.ProviderName != "Lumyte-Graphics-Allocation-Profiling")continue;
            Phase p = Get(results,phase);
            switch(ev.EventName)
            {
                case "Owner":
                    owners[Long(ev,"owner")] = new(Long(ev,"parent"),Str(ev,"origin"),frame);
                    p.OwnerCreates++;
                    Add(p.OwnerOrigins, Str(ev,"origin"),1);
                    break;
                case "Request":
                    requests++;
                    long slot = Long(ev,"slot");
                    slots[slot] = new(Long(ev,"owner"),Str(ev,"element"),Long(ev,"memory"),Long(ev,"count"),Long(ev,"elementBytes"));
                    p.Requests++;
                    break;
                case "Acquire":
                    if(!slots.TryGetValue(Long(ev,"slot"),out Slot? info)){p.NonBufferAcquires++;break;}
                    ownedEvents++;
                    int reason = (int)Long(ev,"reason");
                    double ms = Convert.ToDouble(ev.PayloadByName("milliseconds"));
                    string kind = reason switch {0=>"reuse",1=>"first",2=>"growth",3=>"after-release",_=>"unknown"};
                    Add(p.Reasons,kind,1);
                    Add(p.ReasonMilliseconds,kind,ms);
                    if(reason!=0)
                    {
                        Owner? owner = owners.GetValueOrDefault(info.Owner);
                        string origin = owner?.Origin ?? "root/unknown";
                        Add(p.NewTypes,$"{info.Element}|memory={info.Memory}",1);
                        Add(p.NewOrigins,origin,1);
                        Add(p.NewOwnerPaths,OwnerPath(owners,info.Owner),1);
                        Add(p.NewSlotOwnerAge,owner?.Frame==frame?"owner-created-in-frame":"existing-owner",1);
                        p.CreatedBytes += Long(ev,"count")*info.ElementBytes;
                        p.CreatedMs += ms;
                        p.Created++;
                        if(p.Examples.Count<12)p.Examples.Add(new {frame,slot=Long(ev,"slot"),info.Owner,info.Element,info.Memory,kind,origin,oldCapacity=Long(ev,"previousCapacity"),count=Long(ev,"count"),ms});
                    }
                    break;
                case "Released":
                    if(!slots.TryGetValue(Long(ev,"slot"),out Slot? old))break;
                    p.BufferReleases++;
                    Add(p.ReleaseReasons,Str(ev,"caller"),1);
                    break;
                case "OwnerReleased":
                    p.OwnerReleases++;
                    Add(p.OwnerReleaseStacks,Str(ev,"caller"),1);
                    break;
                case "UnownedCreated":
                    if(!Str(ev,"kind").Contains("Buffer"))break;
                    unownedEvents++;
                    p.UnownedCreated++;
                    Add(p.UnownedNames,Str(ev,"scope")+":"+Str(ev,"name"),1);
                    Add(p.UnownedTypes,Str(ev,"allocation"),1);
                    p.UnownedMs+=Convert.ToDouble(ev.PayloadByName("milliseconds"));
                    break;
                case "PacketPageCreated":
                    p.PacketPages++;
                    p.PacketPageBytes += Long(ev,"bytes");
                    Add(p.PacketPageTypes,Str(ev,"element"),1);
                    break;
                case "PacketPrepared":
                    p.PreparedPackets++;
                    p.PreparedPages += Long(ev,"pages");
                    p.PreparedRecords += Long(ev,"records");
                    break;
                case "EventSourceMessage":
                    throw new InvalidOperationException("Allocation provider error: "+Str(ev,"message"));
            }
        }
        if (ownedEvents == 0 && results.Values.Sum(p=>p.PacketPages)==0) throw new InvalidOperationException("No owned allocation events; verify the 64-bit provider keyword mask.");
        var result = new {input,log.EventsLost,inventory,examples,requests,ownedEvents,unownedEvents,
            phases=results.Select(pair=> new {phase=pair.Key, pair.Value.Frames,pair.Value.Requests,pair.Value.Created,pair.Value.CreatedBytes,pair.Value.CreatedMs,
                pair.Value.PacketPages,pair.Value.PacketPageBytes,pair.Value.PacketPageTypes,pair.Value.PreparedPackets,pair.Value.PreparedPages,pair.Value.PreparedRecords,pair.Value.UnownedCreated,pair.Value.UnownedMs,pair.Value.BufferReleases,pair.Value.OwnerCreates,pair.Value.OwnerReleases,pair.Value.NonBufferAcquires,
                pair.Value.Reasons,pair.Value.ReasonMilliseconds,pair.Value.NewTypes,pair.Value.NewOrigins,pair.Value.NewOwnerPaths,pair.Value.NewSlotOwnerAge,pair.Value.OwnerOrigins,
                pair.Value.ReleaseReasons,pair.Value.OwnerReleaseStacks,pair.Value.UnownedNames,pair.Value.UnownedTypes,pair.Value.Examples})};

        File.WriteAllText(output,JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine($"requests={requests}; owned acquires={ownedEvents}; unowned creates={unownedEvents}; lost={log.EventsLost}");
    }
    static string OwnerPath(Dictionary<long,Owner> owners,long owner) { var path=new List<string>(); for(int i=0;i<8 && owners.TryGetValue(owner,out var value);i++){path.Add(value.Origin);owner=value.Parent;}return string.Join(" <- ",path); }
    static Phase Get(Dictionary<string,Phase> values,string phase){if(!values.TryGetValue(phase,out var value))values[phase]=value=new();return value;}
    static string Str(TraceEvent ev,string name)=>ev.PayloadByName(name)?.ToString()??"";
    static long Long(TraceEvent ev,string name)=>Convert.ToInt64(ev.PayloadByName(name));
    static void Add(Dictionary<string,long> values,string key,long n)=>values[key]=values.GetValueOrDefault(key)+n;
    static void Add(Dictionary<string,double> values,string key,double n)=>values[key]=values.GetValueOrDefault(key)+n;
    sealed record Owner(long Parent,string Origin,string Frame);
    sealed record Slot(long Owner,string Element,long Memory,long Count,long ElementBytes);
    sealed class Phase
    {
        public long PacketPages,PacketPageBytes,PreparedPackets,PreparedPages,PreparedRecords;
        public Dictionary<string,long> PacketPageTypes=[];
        public long Frames,Requests,Created,CreatedBytes,UnownedCreated,BufferReleases,OwnerCreates,OwnerReleases,NonBufferAcquires;
        public double CreatedMs,UnownedMs;
        public Dictionary<string,long> Reasons=[],NewTypes=[],NewOrigins=[],NewOwnerPaths=[],NewSlotOwnerAge=[],OwnerOrigins=[],ReleaseReasons=[],OwnerReleaseStacks=[],UnownedNames=[],UnownedTypes=[];
        public Dictionary<string,double> ReasonMilliseconds=[];
        public List<object> Examples=[];
    }
}
