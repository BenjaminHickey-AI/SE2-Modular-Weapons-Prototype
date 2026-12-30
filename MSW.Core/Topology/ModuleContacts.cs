using ModularShipWeapons.Core.Adapter;

namespace ModularShipWeapons.Core;

// Local mating diagnostics work before a head exists. No ownership or simulation is inferred.
public static class ModuleContacts
{
    public static IEnumerable<Edge> Inspect(IEnumerable<PlacedPart> parts)
    {
        var inputs = new Dictionary<Face, List<(string Id, PortDef Port)>>();
        var outputs = new List<(PlacedPart Part, PortDef Port)>();
        foreach (var part in parts)
        {
            var def = ComponentCatalog.Current.ByKey.GetValueOrDefault(part.Key)?.Part;
            if (def == null || !part.Functional) continue;
            foreach (var socket in def.Ports)
            {
                var port = part.WorldSocket(socket);
                if (port.Output) outputs.Add((part, port));
                else if (port.Role != Role.Supply)
                {
                    var face = new Face(part.Grid, port.Cell, port.Normal);
                    if (!inputs.TryGetValue(face, out var hits)) inputs.Add(face, hits = []);
                    hits.Add((part.Id, port));
                }
            }
        }
        // Report reversible spine and magazine joints once even without a root.
        foreach (var (face, list) in inputs)
        {
            if (list.Count != 1) continue;
            var a = list[0].Port;
            if (SocketType.Find(a.Family)?.SelfMating != true) continue;
            var output = a.Role switch
            {
                Role.MainIn => Role.MainOut,
                Role.FeedIn => Role.FeedOut,
                _ => (Role?)null
            };
            if (output is null) continue;
            if (inputs.TryGetValue(new(face.Grid, face.At + face.Normal, -face.Normal), out var peers) &&
                peers.Count == 1 && string.CompareOrdinal(list[0].Id, peers[0].Id) < 0 &&
                (a with { Role = output.Value }).Accepts(peers[0].Port))
                yield return new(list[0].Id, a.Id, peers[0].Id, peers[0].Port.Id);
        }
        foreach (var (part, port) in outputs)
        {
            if (!inputs.TryGetValue(new(part.Grid, port.Cell + port.Normal, -port.Normal), out var hits) ||
                hits.Count != 1 || !port.Accepts(hits[0].Port)) continue;
            yield return new(part.Id, port.Id, hits[0].Id, hits[0].Port.Id);
        }
    }
}
