namespace MSW.Turrets;

// Timing only. Behaviors never receive inventory or a reference to Feed.
public record struct LoaderState(int Count,double Timer);

public interface ILoaderBehavior
{
    bool LoadsWhileFiring => false;
    void Advance(ref LoaderState state,double seconds) { }
    bool CanPresent(in LoaderState state) => true;
    void Fired(ref LoaderState state) { }
}

public sealed class StandardLoader : ILoaderBehavior
{
    public static StandardLoader Instance { get; } = new();
    private StandardLoader() { }
}
