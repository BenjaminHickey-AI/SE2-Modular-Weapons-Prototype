using System.Collections.Immutable;
using static ModularShipWeapons.Core.Cell;

namespace ModularShipWeapons.Core;

// A single optional attachment to an already resolved weapon. Never a traversal edge.
// Utility networks can span weapons and must not participate in this ownership check.
public sealed record SupportSegment(PlacedPart Block, PartDef Definition, ImmutableArray<string> Owners);
public sealed record SurfaceAttachment(string Weapon, ImmutableHashSet<Cell> Contacts)
{
    // Occupancy and reservations are snapshots for the candidate grid, excluding the candidate itself.
    public static SurfaceAttachment? Match(PlacedPart box, Cell localFace, SupportSegment first,
        SupportSegment second, IReadOnlySet<Cell> occupied, IReadOnlySet<Cell> reserved)
    {
        if (!box.Functional || !Axes.Contains(localFace) || localFace.Cross(X) == default ||
            first.Block.Id == second.Block.Id || first.Definition.Type != second.Definition.Type ||
            first.Definition.Type is not (Kind.Primary or Kind.Secondary) ||
            first.Owners.Length != 1 || second.Owners.Length != 1 ||
            string.IsNullOrWhiteSpace(first.Owners[0]) || first.Owners[0] != second.Owners[0]) return null;

        var normal = box.Turn(localFace);
        var axis = box.Turn(X);
        var broad = localFace == Z || localFace == -Z;
        var transverse = box.Turn(broad ? Y : Z);
        var origin = box.World(localFace == Y ? Y*3 : localFace == Z ? Z : default);
        var contacts = ImmutableHashSet.CreateBuilder<Cell>();
        var volume = new HashSet<Cell>();
        for (int x=0;x<8;x++)
        for (int y=0;y<4;y++)
        for (int z=0;z<2;z++)
        {
            var cell = box.World(new(x,y,z));
            if (occupied.Contains(cell) || reserved.Contains(cell)) return null;
            volume.Add(cell);
        }

        // The two outer strips must coincide with consecutive halves of one face.
        // Measure distances in the candidate frame to reject recessed and axial cells.
        static int Dot(Cell a, Cell b) => a.A*b.A+a.B*b.B+a.C*b.C;
        int? start = null;
        foreach (var segment in new[]{first,second})
        {
            var block = segment.Block;
            var def = segment.Definition;
            if (!block.Functional || block.Grid != box.Grid || block.Key != def.Key ||
                block.Id == box.Id) return null;
            var input = def.Ports.SingleOrDefault(p => p.Role is Role.MainIn or Role.BranchIn);
            if (input == null || block.Turn(input.Normal).Cross(axis) != default) return null;
            var cells = def.Cells.Select(block.World).ToArray();
            if (cells.Any(volume.Contains)) return null;
            var min = cells.Min(c => Dot(c + -origin, normal));
            if (min != 1) return null;
            var strip = cells.Where(c => Dot(c + -origin,normal) == 1).ToArray();
            if (strip.Length != 8) return null;
            int left = strip.Min(c => Dot(c + -origin,axis));
            int offset = strip.Min(c => Dot(c + -origin,transverse));
            if (left is not (0 or 4) || offset < 0 || offset > (broad ? 2 : 0) ||
                start.HasValue && start != offset) return null;
            start = offset;
            for (int i=0;i<4;i++)
            for (int j=0;j<2;j++)
            {
                var c = origin + normal + axis*(left+i) + transverse*(offset+j);
                if (!strip.Contains(c) || reserved.Contains(c) || !contacts.Add(c)) return null;
            }
        }
        return new(first.Owners[0],contacts.ToImmutable());
    }
}
