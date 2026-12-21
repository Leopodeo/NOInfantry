using System;
using System.Collections.Generic;
using System.Linq;
namespace MissionModChecker {
public sealed class EditorDraft {
    public readonly List<Requirement> Rows=new List<Requirement>();
    List<Requirement> baseline=new List<Requirement>();
    static Requirement Copy(Requirement r,bool trim=false){
        Func<string,string> value=s=>trim?s?.Trim():s;
        return new Requirement{id=value(r.id),name=value(r.name),minVersion=value(r.minVersion),url=value(r.url),nommId=value(r.nommId),audioPack=value(r.audioPack),sha256=value(r.sha256)};
    }
    static bool Eq(Requirement a,Requirement b){
        return a.id==b.id&&a.name==b.name&&a.minVersion==b.minVersion&&a.url==b.url&&a.nommId==b.nommId&&a.audioPack==b.audioPack&&a.sha256==b.sha256;
    }
    public bool Dirty => baseline.Count!=Rows.Count || !Rows.Select((r,i)=>Eq(r,baseline[i])).All(b=>b);
    public bool Has(string id) => !String.IsNullOrWhiteSpace(id) && Rows.Any(r=>String.Equals((r.id??"").Trim(),id,StringComparison.OrdinalIgnoreCase));
    public void Load(IEnumerable<Requirement> source) {
        var list=source.Select(r=>Copy(r)).ToList();
        Rows.Clear();Rows.AddRange(list);
        baseline=Rows.Select(r=>Copy(r)).ToList();
    }
    public Requirement Add(Requirement mod) {
        if(mod==null||Rows.Count>=Manifest.Limit||Has(mod.id))return null;
        var clone=Copy(mod);Rows.Add(clone);return clone;
    }
    public List<Requirement> ForSave() {
        var list=Rows.Select(r=>Copy(r,true)).ToList();
        Manifest.Validate(list);
        return list;
    }
    public string Error(Requirement row) {
        try {
            var normalized=Copy(row,true);
            Manifest.Validate(new[]{normalized});
            if(Rows.Count(r=>String.Equals((r.id??"").Trim(),normalized.id,StringComparison.OrdinalIgnoreCase))>1)
                return "This plugin ID appears more than once.";
            return null;
        } catch(FormatException e){return e.Message;}
    }
}
}
