using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Render.Contracts;
using Keen.VRage.Core.Render;
using MSW.Turrets;
using ModularShipWeapons.Core.Adapter;
using SE2Core;
using N = System.Numerics;

namespace ModularShipWeapons.Game;

internal static partial class WeaponClient
{
    private sealed partial class RigSet : IDisposable, IGunnerSession
    {
        private static int next;
        private readonly Dictionary<string, RuntimeModel> cache = new();
        private readonly Dictionary<CubeBlockComponent, Rig> rigs = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<int, TurretControl> controls = new();
        private long last;
        private readonly ShotVisuals.WeaponEffects effects=new();

        private RuntimeModel Model(RenderContracts contracts, string name)
        {
            if (cache.TryGetValue(name, out var model)) return model;
            var ray = name == "Ray";
            var data = ray ? TurretMeshes.Ray() : LoadPiece(name);
            var body = Material("cb933a73-bce4-4224-a7d8-c5083935dac8");
            var detail = Material(ray ? "78f2cbaa-112e-4068-99e7-c146d4da58f2" : "d74fe97a-dbf1-4b0f-8e1b-90f6fa3b1b27");
            var mesh = Pack(data, body, detail, reverseWinding: true);
            try { model = contracts.CreateRuntimeModel(mesh, RenderRuntimeDataType.Debug); }
            catch { mesh.Dispose(); throw; }
            if (!model.IsValid) throw new InvalidOperationException("Invalid T100 model " + name);
            cache.Add(name, model);
            return model;
        }

        public void Add(CubeBlockComponent block, RenderContracts contracts, RootEntity root, RelativeTransform basis, Module module)
        {
            var rig = new Rig(Interlocked.Increment(ref next), root, basis, block, module);
            try
            {
                rig.Update(this, contracts, true);
                rig.Change(this,contracts,rig.Control.Stats.Requested);
                rigs.Add(block, rig);
                controls.Add(rig.Id, rig.Control);
                Log.Write($"T100 instance={rig.Id} gridLocal={basis.Position} cells={block.AABB}");
            }
            catch { rig.Dispose(); throw; }
        }

        public void Remove(CubeBlockComponent block)
        {
            if (!rigs.Remove(block, out var rig)) return;
            if (rig == gunner || rig==burst) ReleaseControl("turret removed");
            effects.Remove(rig.Id);
            controls.Remove(rig.Id);
            rig.Dispose();
            Log.Write($"T100 removed instance={rig.Id}");
        }

        public void Tick(RenderContracts contracts)
        {
            var now = System.Diagnostics.Stopwatch.GetTimestamp();
            float dt = last == 0 ? 0 : Math.Min(.1f, (float)System.Diagnostics.Stopwatch.GetElapsedTime(last, now).TotalSeconds);
            last = now;
            if(ShotVisuals.Enabled)effects.Tick();else effects.Dispose();
            try
            {
                currentContracts=contracts;
                foreach(var weapon in rigs.Values)
                    if(!weapon.Failed) weapon.Refresh(this,contracts);
                TurretCommands.Poll(controls, this);
                if(burst!=null)AdvanceBurst(burst);
                // A disabled camera feature no longer has a prefix to release input.
                if (gunner!=null && !GunnerCamera.Ready) ReleaseControl("camera feature disabled");
            }
            catch (Exception ex)
            {
                ReleaseControl("control failure: " + ex.Message);
            }
            if(effects.Available)
            {
                // Active also includes an external demo. Only the actual gunner owns a sight.
                int sight=GunnerCamera.Active!=null ? gunner?.Id ?? 0 : 0;
                if(effects.HasIgnition)
                    foreach(var rig in rigs.Values)
                        if(!rig.Failed)effects.Identify(rig.Block,rig.Id,rig.Id==sight);
                effects.RenderMuzzles(contracts,sight);
            }
            foreach (var rig in rigs.Values)
            {
                if (rig.Failed) continue;
                try
                {
                    if (rig.Control.Tick(dt) | rig.AnimateBarrel()) rig.Update(this, contracts, false);
                    if(ShotVisuals.Enabled)rig.Thermal(effects);
                }
                catch (Exception ex)
                {
                    if (rig == gunner || rig==burst) ReleaseControl("animation failure");
                    rig.Failed = true;
                    Log.Write($"T100 instance={rig.Id} animation stopped: {ex.Message}");
                }
            }
            if(ShotVisuals.Enabled)effects.FinishFrame();
        }

        public void Dispose()
        {
            ReleaseControl("scene disposed");
            foreach (var rig in rigs.Values) rig.Dispose();
            effects.Dispose();
            barrels.Dispose();
            rigs.Clear();
            controls.Clear();
            foreach (var model in cache.Values)
                model.Dispose();
            cache.Clear();
        }

        internal sealed partial class Rig(int id, RootEntity root, RelativeTransform basis, CubeBlockComponent block, Module module) : IDisposable
        {
            public readonly int Id = id;
            public TurretProfile Profile => TurretProfile.For(module.Id);
            public CubeBlockComponent Block => block;
            public RelativeTransform Basis => basis;
            public readonly TurretControl Control = new(TurretProfile.For(module.Id));
            public AimController Aim = new(TurretProfile.For(module.Id).Limits,TurretProfile.For(module.Id));
            public bool Failed;

            private float travel;
            public bool AnimateBarrel()
            {
                float previous=travel;
                travel=Block.IsDestroyed || Block.Grid==null ? 0 : WeaponLink.Readings.Travel(Block,Profile.Rig.MaxRecoil);
                return travel!=previous;
            }

            private ModelEntity housing, cradle, sleeve, tube, beam;
            private BarrelLayout layout;
            internal float Retraction=>layout.Retraction(Control.Pose,travel);
            internal N.Vector3 RightVent=>layout.Vent(1)-layout.Muzzle;

            public void Update(RigSet set, RenderContracts contracts, bool first)
            {
                var p = Control.Pose;
                var h = basis * Local(p.Housing);
                var c = basis * Local(p.Cradle);
                var t = basis * Local(layout.Front(p,travel));
                if (first)
                {
                    housing = Create(set, contracts, Profile.Rig.Housing, h);
                    cradle = Create(set, contracts, Profile.Rig.Cradle, c);

                }
                else
                {
                    housing.UpdateTransform(h);
                    cradle.UpdateTransform(c);
                    sleeve.UpdateTransform(c);
                    tube.UpdateTransform(t);
                }
                if (Control.Ray)
                {
                    var transform = basis * Local(p.Tube with { Translation = p.Muzzle });
                    if (!beam.IsValid) beam = Create(set, contracts, "Ray", transform);
                    else beam.UpdateTransform(transform);
                }
                else if (beam.IsValid) Release(ref beam);
            }

            private ModelEntity Create(RigSet set, RenderContracts contracts, string name, RelativeTransform transform)
            {
                var entity = contracts.CreateModelEntity("MSW T100 " + name, set.Model(contracts, name), transform, root);
                if (!entity.IsValid) throw new InvalidOperationException("Invalid T100 entity " + name);
                return entity;
            }

            private static void Release(ref ModelEntity entity)
            {
                if (!entity.IsValid) return;
                entity.Dispose();
                entity = default;
            }

            public void Dispose()
            {
                detached?.Remove(Id);
                Release(ref beam);
                Release(ref tube);
                Release(ref sleeve);
                ReleaseBarrel();
                Release(ref cradle);
                Release(ref housing);
            }
        }
    }
}
