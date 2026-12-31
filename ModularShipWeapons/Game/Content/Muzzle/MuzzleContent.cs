using System.Text;
using System.Text.Json.Nodes;
using Keen.VRage.Library.Filesystem;
using Keen.VRage.Library.Filesystem.StorageManagers;
using Keen.VRage.Library.Utils;
using MSW.Turrets;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static partial class ContentRegistration
{
    internal static class MuzzleContent
    {
        internal static readonly MuzzleLayer[] Layers=Enum.GetValues<MuzzleLayer>();
        private static Guid Key(int group,MuzzleLayer layer)=>new(0x51ca3c2d,0x4a85,0x4911,
            0x86,0x59,0xd4,0x62,0x01,0x24,(byte)group,(byte)layer);
        internal static Guid Effect(MuzzleLayer layer)=>Key(1,layer);
        internal static Guid Emitter(MuzzleLayer layer)=>Key(2,layer);
        internal static Guid Texture(MuzzleLayer layer)=>Key(3,layer);
        internal static readonly Guid[] Definitions=Layers.Select(Emitter).Concat(Layers.Select(Effect)).ToArray();
        internal static volatile bool Ready;

        // Work on fresh copies of the already fingerprinted silent templates.
        internal static void Append(Dictionary<Guid,BlockRecipe.Item> items)
        {
            try
            {
                if(Definitions.Any(items.ContainsKey))throw new InvalidDataException("Muzzle ID conflict");
                var additions=new Dictionary<Guid,BlockRecipe.Item>();
                var source=items[SteamContent.JetEmitter];
                var effect=items[SteamContent.JetEffect];
                foreach(var layer in Layers)
                {
                    var emitter=JsonNode.Parse(source.Bytes)!;
                    var fx=JsonNode.Parse(effect.Bytes)!;
                    Configure(emitter["$Value"]!,layer);
                    var value=fx["$Value"]!;
                    value["Guid"]=Effect(layer).ToString();
                    value["EffectDuration"]=2;
                    value["EffectDurationVariation"]=0;
                    value["EffectMaxDistance"]=MuzzlePool.Range;
                    var entry=value["ParticleEmitters"]![0]!["Value"]!;
                    entry["Definition"]=Emitter(layer).ToString();
                    var p=entry["Parameters"]!;
                    p["GlobalScaleFactor"]=1;
                    p["EmitterLifeTime"]=2;
                    p["EmitterStartTime"]=0;
                    p["GravityMultiplier"]=0;
                    p["WindMultiplier"]=0;
                    additions.Add(Emitter(layer),new(source.Template,Encoding.UTF8.GetBytes(emitter.ToJsonString())));
                    additions.Add(Effect(layer),new(effect.Template,Encoding.UTF8.GetBytes(fx.ToJsonString())));
                }
                foreach(var pair in additions)items.Add(pair.Key,pair.Value);
            }
            catch(Exception e){Log.Write($"MSW muzzle definitions skipped: {e.Message}");}
        }

        private static void Configure(JsonNode gas,MuzzleLayer layer)
        {
            var tile=MuzzleArt.Tile(layer);
            bool smoke=!tile.Additive;
            gas["Guid"]=Emitter(layer).ToString();
            var frames=gas["AnimationParameters"]!;
            frames["AtlasTexture"]="{G}"+Texture(layer);
            frames["TextureIsAdditive"]=!smoke;
            int side=tile.Frames==1 ? 1 : 4;
            frames["NumFramesInAtlas"]=new JsonObject{["X"]=side,["Y"]=tile.Frames/side};
            frames["NumFramesInAnimation"]=tile.Frames;
            frames["AnimationFramerate"]=tile.Frames;
            // In retail the blended sampling branch needs a bound flow map.
            // Zero strength interpolates adjacent tiles without warping them.
            if(side==4)frames["FlowMapTexture"]="{G}"+Texture(MuzzleLayer.Glow);
            frames["FlowMapStrength"]=0;
            frames["AnimationStartTimeVariance"]=0;
            var flags=gas["EmitterFlags"]!;
            flags["EnableCollisions"]=false;
            flags["EnableLighting"]=smoke;
            flags["EnableRandomRotation"]=false;
            flags["EnableLocalRotation"]=layer is not (MuzzleLayer.Front or MuzzleLayer.Glow);
            flags["EnableAxisOrientedBillboard"]=false;
            flags["EnableLocalSpaceSimulation"]=true;
            flags["AlwaysVisibleInFirstPersonView"]=false;
            var emission=gas["EmissionParameters"]!;
            emission["ParticleBurst"]=1;
            emission["ParticleLifeSpanVariance"]=0;
            emission["AngularVelocity"]=0;
            emission["AngularVelocityVariance"]=0;
            static JsonObject Vector(int x=0)=>new(){["X"]=x,["Y"]=0,["Z"]=0};
            emission["Direction"]=Vector(1);
            emission["RotationAngle"]=Vector();
            emission["RotationAngleVariance"]=Vector();
            gas["SimulationParameters"]!["EmitterMotionInheritance"]=0;
            var render=gas["RenderingParameters"]!;
            foreach(string name in new[]{"CameraBias","HueColorVariance","SaturationColorVariance",
                "ValueColorVariance","ParticleSizeVariance","DistanceScalingFactor"})render[name]=0;
            render["CameraSoftRadius"]=.16;
            render["SoftParticleDistanceScale"]=.045;
            // Keep native dictionary key IDs and interpolation metadata intact.
            foreach(var line in gas["TimeLines"]!.AsObject())
            foreach(var key in line.Value!["KeyFrames"]!["_data"]!.AsArray())
            {
                var row=key!["Value"]!;
                if(row["Value"] is JsonObject curve && curve["KeyFrames"] is {} keys)
                {
                    foreach(var point in keys["_data"]!.AsArray())
                        point!["Value"]!["Value"]=line.Key switch
                        {
                            "Color"=>new JsonObject{["X"]=1,["Y"]=1,["Z"]=1,["W"]=1},
                            "ParticleSize"=>.5,"ParticleThickness"=>1,
                            "ScatteringIntensity"=>smoke ? .65 : 0,
                            "Emissivity"=>layer switch
                            {
                                MuzzleLayer.Smoke=>.38,MuzzleLayer.Glow=>4,MuzzleLayer.Gas=>5,
                                MuzzleLayer.Core=>20,MuzzleLayer.Spark=>24,_=>12
                            },_=>0
                        };
                }
                else row["Value"]=line.Key switch
                {
                    "EmitterSize" or "Offset"=>Vector(),"ParticleLifeSpan"=>2,_=>0
                };
            }
        }

        internal static Dictionary<Guid,BlockRecipe.Item> Register(Dictionary<Guid,BlockRecipe.Item> content)
        {
            Ready=false;
            if(!content.ContainsKey(Effect(MuzzleLayer.Core)))return content;
            try
            {
                var cache=Singleton<FileSystem>.Instance.ContentCache;
                var temp=TempStorageManager.Instance;
                foreach(var layer in Layers)
                {
                    var handle=new ResourceHandle(Texture(layer));
                    string path=$@"MSW\Effects\Muzzle-v3-{layer}.dds";
                    var file=temp.GetFileHandle(path);
                    bool mapped=cache.TryTranslateResourceHandle(handle,out var existing);
                    if(mapped && !existing.Equals(file) ||
                        cache.TryTranslateFileHandle(file,out var owner) && !owner.Equals(handle))
                        throw new InvalidDataException("Muzzle texture mapping conflict");
                    if(!mapped || !file.Exists())
                    {
                        using var input=typeof(MuzzleContent).Assembly.GetManifestResourceStream($"MSW.Muzzle.{layer}.dds")
                            ?? throw new InvalidDataException("Missing muzzle atlas");
                        var target=temp.GetFileHandleWritable(path);
                        target.CreateDirectories();
                        using(var output=target.Open(FileMode.Create,FileAccess.Write,FileShare.Read))input.CopyTo(output);
                        if(!mapped)cache.SetMapping(handle,file);
                    }
                    if(!cache.TryTranslateResourceHandle(handle,out var resolved) || !resolved.Equals(file) || !resolved.Exists())
                        throw new InvalidDataException("Muzzle texture unavailable");
                }
                Ready=true;
                Log.Write("MSW nine muzzle textures registered");
                return content;
            }
            catch(Exception e)
            {
                Log.Write($"MSW muzzle atlases unavailable: {e.Message}");
                var fallback=new Dictionary<Guid,BlockRecipe.Item>(content);
                foreach(var key in Definitions)fallback.Remove(key);
                return fallback;
            }
        }
    }
}
