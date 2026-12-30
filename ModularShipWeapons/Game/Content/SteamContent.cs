using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Keen.VRage.Library.Filesystem;
using Keen.VRage.Library.Filesystem.StorageManagers;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace ModularShipWeapons.Game;

// Isolated World definitions use the installed gas behavior with an MSW
// opacity atlas. Never modify a live definition or write into the game folder.
internal static partial class ContentRegistration
{
    internal static class SteamContent
    {
        internal static readonly Guid Emitter=new("38179291-983d-40ee-986a-74da615b218e");
        internal static readonly Guid Effect=new("75cb4ee6-a7cb-44aa-a7b5-7485b72a29dc");
        internal static readonly Guid JetEmitter=new("48196490-7dd9-4255-b72d-62fd5aa2acb0");
        internal static readonly Guid JetEffect=new("8de63290-fbd7-499d-a759-820607b34ff7");
        internal static readonly Guid[] Definitions=[Emitter,Effect,JetEmitter,JetEffect];
        internal static readonly Guid Texture=new("10dd5cb3-65a8-462b-8f55-c1008f977078");
        internal static volatile bool Ready;

        internal static void Append(string directory,Dictionary<Guid,BlockRecipe.Item> items)
        {
            try
            {
                var folder=Path.Combine(directory,"..","GameData","Vanilla","Content","System","Particles",
                    "Tools and Weapons","RocketLauncher");
                JsonNode Template(string name,string hash)
                {
                    byte[] bytes=File.ReadAllBytes(Path.Combine(folder,name+".def"));
                    if(Convert.ToHexString(SHA256.HashData(bytes))!=hash)throw new InvalidDataException(name);
                    return JsonNode.Parse(Encoding.UTF8.GetString(bytes).TrimStart((char)0xfeff))!;
                }
                var emitter=Template("ParticleEmitter_RocketLauncherLaunch_Smoke",
                    "8DE56F9ADD6FD736677CB37A22BA148B7E96F408F1EF2DD0B5DF849011864EE5");
                var effect=Template("RocketLauncherLaunch_ParticleEffect",
                    "064802DD468745AF2F02CDDA3BAF59B55571063DA72AA9F9B97BB3B781447EBF");
                var gas=emitter["$Value"]!;
                var fx=effect["$Value"]!;
                Guid baseEmitter=Guid.Parse(gas["Guid"]!.GetValue<string>());
                Guid baseEffect=Guid.Parse(fx["Guid"]!.GetValue<string>());
                gas["Guid"]=Emitter.ToString();
                var frames=gas["AnimationParameters"]!;
                frames["AtlasTexture"]="{G}"+Texture;
                frames["TextureIsMonochromatic"]=false;
                frames["NumFramesInAtlas"]=new JsonObject{["X"]=4,["Y"]=4};
                frames["FirstFrameIndex"]=0;
                frames["NumFramesInAnimation"]=16;
                frames["AnimationFramerate"]=36;
                gas["RenderingParameters"]!["AlphaMultiplier"]=1;
                fx["Guid"]=Effect.ToString();
                fx["ParticleEmitters"]![0]!["Value"]!["Definition"]=Emitter.ToString();
                var first=new BlockRecipe.Item(baseEmitter,Encoding.UTF8.GetBytes(emitter.ToJsonString()));
                var second=new BlockRecipe.Item(baseEffect,Encoding.UTF8.GetBytes(effect.ToJsonString()));
                // The sight pair is serialized above. Only the external jet
                // replaces the native two-particle burst with a single puff.
                gas["Guid"]=JetEmitter.ToString();
                gas["EmissionParameters"]!["ParticleBurst"]=1;
                fx["Guid"]=JetEffect.ToString();
                fx["ParticleEmitters"]![0]!["Value"]!["Definition"]=JetEmitter.ToString();
                var jet=new BlockRecipe.Item(baseEmitter,Encoding.UTF8.GetBytes(emitter.ToJsonString()));
                var stream=new BlockRecipe.Item(baseEffect,Encoding.UTF8.GetBytes(effect.ToJsonString()));
                foreach(var key in Definitions)
                    if(items.ContainsKey(key))throw new InvalidDataException("Steam ID conflict");
                items.Add(Emitter,first);
                items.Add(Effect,second);
                items.Add(JetEmitter,jet);
                items.Add(JetEffect,stream);
            }
            catch(Exception e){Log.Write($"MSW custom steam skipped: {e.Message}");}
        }

        internal static Dictionary<Guid,BlockRecipe.Item> Register(Dictionary<Guid,BlockRecipe.Item> content)
        {
            Ready=false;
            if(!content.ContainsKey(Effect))return content;
            try
            {
                var cache=Singleton<FileSystem>.Instance.ContentCache;
                var handle=new ResourceHandle(Texture);
                const string path=@"MSW\Effects\Steam-CBA157B9.dds";
                var temp=TempStorageManager.Instance;
                var file=temp.GetFileHandle(path);
                bool mapped=cache.TryTranslateResourceHandle(handle,out var existing);
                if(mapped && !existing.Equals(file) ||
                    cache.TryTranslateFileHandle(file,out var owner) && !owner.Equals(handle))
                    throw new InvalidDataException("Steam texture mapping conflict");
                if(!mapped || !file.Exists())
                {
                    using var input=typeof(SteamContent).Assembly.GetManifestResourceStream("MSW.Steam.dds")
                        ?? throw new InvalidDataException("Missing steam atlas");
                    var target=temp.GetFileHandleWritable(path);
                    target.CreateDirectories();
                    using(var output=target.Open(FileMode.Create,FileAccess.Write,FileShare.Read))input.CopyTo(output);
                    if(!mapped)cache.SetMapping(handle,file);
                }
                if(!cache.TryTranslateResourceHandle(handle,out var resolved) || !resolved.Equals(file) || !resolved.Exists())
                    throw new InvalidDataException("Steam atlas mapping unavailable");
                Ready=true;
                Log.Write("MSW steam atlas registered");
                return content;
            }
            catch(Exception e)
            {
                Log.Write($"MSW steam atlas unavailable: {e.Message}");
                var fallback=new Dictionary<Guid,BlockRecipe.Item>(content);
                foreach(var key in Definitions)fallback.Remove(key);
                return fallback;
            }
        }
    }
}
