using System.Collections.Immutable;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using MSW.Turrets;

// Compiled by tests only. Verification/proof.ps1 copies this into a disposable build.
namespace MSW.Proof;

public static class DevelopmentContent
{
    public sealed class Belt : ILoaderBehavior
    {
        public bool LoadsWhileFiring => true;
    }

    public static IEnumerable<ComponentDef> Include(IEnumerable<ComponentDef> source)
    {
        var all=source.ToArray();
        foreach(var c in all)yield return c;
        ComponentDef Variant(string asset,string key,string prefix,string text)
        {
            var c=all.Single(x=>x.Identity.AssetKey==asset);
            var slots=Enumerable.Range(0,9).Select(i=>Guid.Parse(prefix+(char)('0'+i))).ToImmutableArray();
            var id=new ComponentIdentity(slots[2],"Proof_"+key,key,slots);
            var ports=c.Part.Ports.Select(p=>p with { Family=p.Family.Replace(".100",".50") }).ToImmutableArray();
            return c with {
                Identity=id, Part=c.Part with { Key=id.Key,Ports=ports,GaugeClass=50 },
                View=c.View with { Name="MSW Proof "+key,Description="MSW development fixture. "+text },
                Stage=c.Turret==null?ContentStage.Modules:ContentStage.Turret
            };
        }
        var head=Variant("T100","ProofHead","7af42f01-b78a-4b85-9671-ccab5089100","Two sockets, 50 mm class.");
        var t=head.Turret!;
        yield return head with {
            Part=head.Part with { Ports=[..head.Part.Ports.Take(3)] },
            Turret=t with { BoreClass=50, ReferenceGauge=50, Barrel=t.Barrel with { MaxGauge=50 } }
        };
        yield return Variant("PrimarySpine","ProofSpine","7af42f02-b78a-4b85-9671-ccab5089100","50 mm primary spine.");
        var loader=Variant("Loader100","ProofBelt","7af42f03-b78a-4b85-9671-ccab5089100","Loads during firing.");
        yield return loader with {
            Loader=new(new LoaderProfile { Behavior=new Belt() },
                loader.Loader!.Cargo with { DummyKey=new("7af42f03-b78a-4b85-9671-ccab50891009") })
        };
        yield return Variant("MagazineDeep","ProofSmall","7af42f04-b78a-4b85-9671-ccab5089100","Capacity 1,000 units.")
            with { Magazine=new(1000) };
    }
}
