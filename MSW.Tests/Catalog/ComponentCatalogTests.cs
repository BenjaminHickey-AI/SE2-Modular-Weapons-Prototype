using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using ModularShipWeapons;
using ModularShipWeapons.Core;
using ModularShipWeapons.Core.Adapter;
using MSW.Turrets;
using Xunit;
using static ModularShipWeapons.Core.Cell;

public class ComponentCatalogTests
{
    private static readonly ComponentCatalog Catalog = ComponentCatalog.Current;

    [Fact]
    public void ValidateContent()
    {
        Assert.Equal(15, Catalog.All.Length);
        Assert.Equal(Catalog.All.Select(c => c.Part), Catalog.Parts);
        // Also reserve the native ammo packages, loaded ammo, menu root, sections and icon handles.
        var ids = new HashSet<Guid> { Guid.Empty };
        foreach (string id in new[] {
            "7f245d06-1468-4144-a7c3-859fd3acdaba","90279206-088a-4e70-afce-2b5b9d683dcc","eca59b93-8b40-4a12-a625-976e13ecab15",
            "e5a66c19-a880-462a-ae05-c05c510dbbe1","e5a66c19-a880-462a-ae05-c05c510dbbe2","e5a66c19-a880-462a-ae05-c05c510dbbe3"
        }) Assert.True(ids.Add(Guid.Parse(id)));
        for (int i=0; i<=5; i++) Assert.True(ids.Add(new($"73096dca-67f8-40b4-9f69-29e61e600ba{i}")));
        void Icon(string key) => Assert.True(ids.Add(new(SHA256.HashData(Encoding.UTF8.GetBytes("MSW.Icons."+key)).AsSpan(0,16))));
        foreach (var key in new[]{"Category","AmmoAP","AmmoHE","AmmoTracer"}) Icon(key);
        foreach (var c in Catalog.All)
        {
            var id = c.Identity;
            Assert.Same(c, Catalog.ById[id.Id]);
            Assert.Same(c, Catalog.ByKey[c.Part.Key]);
            Assert.Equal(id.Key, c.Part.Key);
            Assert.Equal(id.Id, id.DefinitionSlots[2]);
            Assert.Equal(9, id.DefinitionSlots.Length);
            foreach (var slot in id.DefinitionSlots) Assert.True(ids.Add(slot), slot.ToString());
            if (c.Stage is ContentStage.Modules or ContentStage.Turret)
                for (int i=0; i<9; i++) Assert.Equal(id.Id.ToString()[..^1]+i, id.DefinitionSlots[i].ToString());
            if (c.Loader != null) Assert.True(ids.Add(c.Loader.Cargo.DummyKey));
            {
                Icon(id.AssetKey);
                Assert.False(string.IsNullOrWhiteSpace(c.View.Description));
                Assert.True(Read("MSW.Icons."+id.AssetKey+".png").AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}));
            }
            Assert.False(string.IsNullOrWhiteSpace(c.View.Name));
            c.Part.Validate();
            foreach (var port in c.Part.Ports)
                Assert.Contains(port.Family, new[]{"msw.main.100","msw.side.100","msw.branch.100","msw.machine.100","msw.feed.100","msw.ring.50"});
            var kind = c.Part.Type;
            Assert.Equal(kind == Kind.Head, c.Turret != null);
            Assert.Equal(kind == Kind.Loader, c.Loader != null);
            Assert.Equal(kind == Kind.Magazine, c.Magazine != null);
            Assert.Equal(kind == Kind.Upgrade, c.Upgrade != null);
            if (c.Cooler != null)
            {
                Assert.Equal(Kind.Cooler, kind);
                Assert.Equal(PowerDemand.WhileHot, c.Power?.Demand);
            }
            if (c.Upgrade?.Effects.Any(e => e.Stacking == Stacking.PoweredMultiplicative) == true)
                Assert.Equal(PowerDemand.WhileFiring, c.Power?.Demand);
            if (c.Power != null) Assert.True(c.Power.RatedKw > 0);
            VerifyMesh(c);
            if (c.Turret != null) VerifyTurret(c);
        }
    }

    // Resolve the existing plugin includes on any OS without loading game assemblies.
    private static readonly Dictionary<string,string> Files = Resources();

    private static Dictionary<string,string> Resources()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../ModularShipWeapons"));
        var project = System.Xml.Linq.XDocument.Load(Path.Combine(root,"ModularShipWeapons.csproj"));
        var files = new Dictionary<string,string>(StringComparer.Ordinal);
        foreach (var item in project.Descendants("EmbeddedResource"))
        {
            IEnumerable<string> Expand(string attribute) =>
                ((string?)item.Attribute(attribute) ?? "").Split(';',StringSplitOptions.RemoveEmptyEntries)
                .Select(p => Path.GetFullPath(p.Replace('\\','/'),root))
                .SelectMany(p => Directory.EnumerateFiles(Path.GetDirectoryName(p)!,Path.GetFileName(p)));
            foreach (var path in Expand("Include").Except(Expand("Exclude")))
            {
                var name = item.Attribute("LogicalName")!.Value.Replace("%(Filename)",Path.GetFileNameWithoutExtension(path));
                files.Add(name,path);
            }
        }
        return files;
    }

    private static byte[] Read(string resource) => File.ReadAllBytes(Files[resource]);

    private static void VerifyMesh(ComponentDef c)
    {
        var size = c.Native.Size;
        Assert.Equal(new Bounds(default,size + new Cell(-1,-1,-1)), Bounds.Of(c.Part.Cells));
        var data = Read(c.View.MeshResource);
        var mesh = c.Turret != null ? TurretMeshes.Read(c.Turret.Rig.Ring,data) :
            c.Stage == ContentStage.Spine ? Mswm.Read(data) : ModuleCatalog.ById[c.Identity.Id].Read(data);
        var n = c.Native.Basis.Apply(size);
        var half = Vector3.Abs(new Vector3(n.A,n.B,n.C))/8;
        Assert.True(Vector3.Distance(-half,mesh.Min) < .0001f, c.Identity.Key);
        Assert.True(Vector3.Distance(half,mesh.Max) < .0001f, c.Identity.Key);
    }

    private static void VerifyTurret(ComponentDef c)
    {
        var t = c.Turret!;
        var b = t.Barrel;
        Assert.InRange(b.MinGauge,25,b.MaxGauge);
        Assert.InRange(b.MaxGauge,b.MinGauge,400);
        Assert.True(b.GaugeStep > 0);
        var ammo = new AmmoBalance();
        foreach (var gauge in new[]{b.MinGauge,b.MaxGauge})
        {
            Assert.True(Ballistics.Standard.At(gauge).Speed > 0);
            Assert.True(ammo.Cost(gauge) > 0);
            BarrelMesh.Build(gauge,b.Standard);
        }
        foreach (var stem in new[]{t.Rig.Ring,t.Rig.Housing,t.Rig.Cradle,t.Rig.BarrelStyle})
            TurretMeshes.Read(stem,Read($"MSW.T100.{stem}.mswm"));
        // Try every shipped upgrade in all ring positions together with the center spine.
        foreach (var upgrade in Catalog.All.Where(d => d.Upgrade != null))
        {
            var occupied = c.Part.Cells.ToHashSet();
            foreach (var socket in c.Part.Ports)
            {
                var part = socket.Role == Role.Ring ? upgrade.Part : ProductionCatalog.Primary;
                var plug = part.Ports.Single(p => socket.Accepts(p) && p.Normal == -socket.Normal);
                var origin = socket.Cell + socket.Normal + -plug.Cell;
                foreach (var cell in part.Cells) Assert.True(occupied.Add(origin+cell), part.Key);
            }
        }
    }

    [Fact]
    public void DuplicateIdentitiesFailClosed()
    {
        var c = Catalog.All[0];
        Assert.Throws<ArgumentException>(() => new ComponentCatalog([c,c with { Identity = c.Identity with { Key = "other" } }]));
        Assert.Throws<ArgumentException>(() => new ComponentCatalog([c,c with { Identity = c.Identity with { Id = Guid.Empty } }]));
    }

    [Fact]
    public void LegacyPresentationAndShapeRules()
    {
        Assert.Same(ProductionCatalog.Primary,Catalog.ByKey[ProductionCatalog.Spine].Part);
        Assert.Equal(new[]{"PrimarySpine","SecondarySpine","Loader100","MagazineDeep",
            "Pump","T100","Reinforcement","TraverseDrive","ElevationDrive",
            "Stabilizer","RecoilDamper","BarrelExtension","ThermalJacket","FireControlComputer","RecoilAbsorber"},
            Catalog.All.Select(c => c.Identity.AssetKey));
        foreach (var c in Catalog.All)
        {
            var key = c.Identity.AssetKey;
            var kind = c.Part.Type;
            Assert.Null(c.View.InspectorNote);
            Assert.Equal(kind switch {
                Kind.Primary => ContentStage.Spine,
                Kind.Head or Kind.Upgrade => ContentStage.Turret, _ => ContentStage.Modules
            }, c.Stage);
            Assert.Equal(kind switch {
                Kind.Head => MenuSection.Weapons, Kind.Primary or Kind.Secondary => MenuSection.Spines,
                Kind.Loader or Kind.Magazine => MenuSection.Ammunition, Kind.Cooler or Kind.Passive => MenuSection.Cooling,
                Kind.Upgrade => MenuSection.Upgrades, _ => throw new InvalidOperationException()
            }, c.View.Section);
            Assert.Equal(kind switch {
                Kind.Primary => "MSW.Spine.mswm", Kind.Head => "MSW.T100.Ring.mswm",
                Kind.Magazine => "MSW.Magazine.mswm", _ => $"MSW.{key}.mswm"
            },c.View.MeshResource);
            var custom = kind == Kind.Head || CompoundGeometry.Boxes.ContainsKey(c.Part.Model);
            Assert.Equal(custom,c.Native.ReplacesOccupancy);
            Assert.Equal(custom && kind != Kind.Head ? MountStyle.ExposedCells : MountStyle.SixRectangles,c.Native.Mounts);
            Assert.Equal<Cell?>(custom ? kind is Kind.Secondary or Kind.Passive ? X : Y : null,c.Native.ProbeAxis);
            Assert.Equal(key switch {
                "Loader100" => new Cell(-4,0,-1), "MagazineDeep" => new(-3,0,-1),
                "T100" => new(-3,0,-3), "RecoilAbsorber" => new(-3,-1,0),
                "RecoilDamper" or "BarrelExtension" => -Y,
                _ when kind is Kind.Upgrade => default, _ => new(-1,-1,-1)
            }, c.Native.NativeMin);
            if (kind == Kind.Primary)
            {
                Assert.Equal(Rotation.Identity,c.Native.Basis);
                Assert.Equal<Guid?>(new Guid("3765ea48-b456-45f5-a251-7041c6102370"),c.Native.ProxyModel);
                Assert.Equal("MSW Primary Spine",c.View.Name);
            }
            else
            {
                var m = ModuleCatalog.ByKey[c.Part.Key];
                Assert.Same(m.Part,c.Part);
                Assert.Equal(m.Name,c.View.Name);
                Assert.Equal(m.Part.Model,key);
                Assert.Equal(Guid.Parse(m.ModelId),c.Native.ProxyModel);
            }
        }
    }

    [Fact]
    public void LegacyCapabilities()
    {
        foreach (var c in Catalog.All)
        {
            var key = c.Identity.AssetKey;
            Assert.Equal(key == "Pump" ? new CoolerSpec(WeaponHeat.PumpRate) : null,c.Cooler);
            Assert.Equal(key switch {
                "Pump" => new PowerSpec(WeaponHeat.PumpKw,PowerDemand.WhileHot),
                "FireControlComputer" => new(Accuracy.ComputerKw,PowerDemand.WhileFiring), _ => null
            },c.Power);
            if (c.Magazine != null) Assert.Equal(AmmoBalance.MagazineUnits,c.Magazine.CapacityUnits);
            if (c.Upgrade is not { } u) continue;
            var type = Enum.Parse<Upgrade>(key);
            Assert.Equal((int)type,u.DisplayOrder);
            var t = Tuning.T100;
            Assert.Equal(type switch {
                Upgrade.Reinforcement => new StatEffect(WeaponStat.Durability,Stacking.DiminishingBonus,t.Reinforcement),
                Upgrade.TraverseDrive => new(WeaponStat.Traverse,Stacking.DiminishingBonus,t.Traverse),
                Upgrade.ElevationDrive => new(WeaponStat.Elevation,Stacking.DiminishingBonus,t.Elevation),
                Upgrade.Stabilizer => new(WeaponStat.Acceleration,Stacking.DiminishingBonus,t.Stabilizer),
                Upgrade.RecoilDamper => new(WeaponStat.Recoil,Stacking.Multiplicative,t.Damper),
                Upgrade.BarrelExtension => new(WeaponStat.BarrelSupport,Stacking.Additive,t.Extension),
                Upgrade.ThermalJacket => new(WeaponStat.HeatCapacity,Stacking.DiminishingBonus,t.Thermal),
                Upgrade.FireControlComputer => new(WeaponStat.Dispersion,Stacking.PoweredMultiplicative,Accuracy.ComputerBonus),
                _ => throw new ArgumentOutOfRangeException()
            },Assert.Single(u.Effects));
        }
        var loader = Catalog.ByKey["MSW_Loader100"].Loader!;
        Assert.Equal(new LoaderProfile(1,new Feed { Type = RoundKind.Tracer }.Seconds(1)),loader.Profile);
        float half = MathF.Sqrt(.5f);
        Assert.Equal(new CargoPort(new(1.1f,.375f,.125f),new(0,-half,0,half),new("3e71d702-fc59-487a-81d4-6b3526b30b09")),loader.Cargo);
        var turret = Catalog.ByKey["MSW_T100"].Turret!;
        var pose = T100Pose.Evaluate(0,0,1);
        var panel = PanelSettings.Standard;
        Assert.Equal(new TurretProfile(100,Tuning.T100,AimLimits.T100,WeaponHeat.T100Passive,Rates.BaseCapacity,
            new(pose.Housing.Translation,new(0,.68f,-.30f),.14f,new(0,.32f,-.95f),"Ring","Housing","Cradle","Tube100"),
            new(panel.Traverse,panel.Elevation,panel.MinPitch,panel.MaxPitch)) { SocketCount=4 },turret);
        Assert.Equal(pose.Cradle.Translation,turret.Rig.YawPivot+turret.Rig.PitchPivot);
        Assert.Equal(pose.Tube.Translation,pose.Cradle.Translation+Vector3.UnitZ*turret.Rig.MaxRecoil);
    }
}
