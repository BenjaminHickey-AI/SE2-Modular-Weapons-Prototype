namespace MSW.Turrets;

// Cartridge silhouettes are a proportional display. Only the adjacent
// whole-shot counters are literal, including for multi-magazine groups.
public readonly record struct MagazineStrip(int Slots,float Height,float Fill)
{
    public static MagazineStrip For(int gauge,in LoaderRow row)
    {
        float size=Math.Clamp((gauge-25)/75f,0,1);
        int slots=(int)MathF.Round(36-16*size);
        float fill=row.Capacity>0 ? (float)Math.Clamp(row.Progress/row.Capacity,0,1) : 0;
        return new(slots,9+7*size,fill);
    }

    public float Cartridge(int index)=>Math.Clamp(Fill*Slots-index,0,1);
}
