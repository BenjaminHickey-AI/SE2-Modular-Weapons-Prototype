using Keen.Game2.Client.GameSystems.CameraSystems;
using Keen.Game2.Client.GameSystems.GPS;
using Keen.VRage.Library.Mathematics;
using Keen.VRage.Render.Contracts;
using Keen.VRage.Core.Render;
using Keen.VRage.UI.EngineComponents;
using MSW.Turrets;
using SE2Core;
using Keen.VRage.Core;

namespace ModularShipWeapons.Game;

internal static partial class GunnerHud
{
    private static long generation,stamp,drawn;
    internal static long Ticket=>Interlocked.Read(ref generation);
    private static GunnerFrame staged;
    private static Viewport viewport;
    private static readonly GunnerDisplay display=new();
    internal static readonly bool Trace=Environment.GetEnvironmentVariable("MSW_TRACE_GUNNER")=="1";
    private static long nextTrace;
    private static WorldTransform submitted;

    private static Feature? feature;
    internal static bool Enabled=>feature?.On==true && RenderOptions.Hud;
    internal static void Declare()
    {
        if(Feature.Offline || RenderOptions.Hud)
            feature=Feature.Define("MSW gunner instruments",f=>
                f.Postfix(typeof(GPSMarkerRenderSessionComponent),"DrawHUDMarkers",typeof(GunnerHud),nameof(Draw),args:[]));
    }

    internal static void Stage(in GunnerFrame frame)=>staged=frame;
    internal static void Clear(bool detach=false)=>Interlocked.Increment(ref generation);

    internal static void Submitted(long ticket,long frame,CameraComponent camera,in WorldTransform view)
    {
        if(ticket!=Ticket || staged.Ticket!=ticket || !Enabled) return;
        var p=camera.ProjectionMatrix;
        var res=camera.Resolution;
        viewport=new(0,0,res.X,res.Y,p.M11,p.M22,Math.Max(.001f,Math.Abs(p.M43)));
        submitted=view;
        stamp=frame;
    }

    private static void Draw(CameraComponent ____cameraComponent,RenderContracts ____renderContracts,
        UIEngineComponent ____uiEngineComponent,GPSMarkersSessionComponentDefinition ____definition)
    {
        if(stamp==drawn || !Enabled || ____cameraComponent==null || staged.Ticket!=Ticket || GunnerCamera.Active!=____cameraComponent ||
            !____uiEngineComponent.ScreenManager.UIVisible || viewport.Scale<=0) return;
        drawn=stamp;
        var start=System.Diagnostics.Stopwatch.GetTimestamp();
        using var batch=____renderContracts.GetUISystem().CreateImmediateMainViewBatch(49,"MSW");
        display.Render(batch,____definition,viewport,in staged);
        if(Trace && Environment.TickCount64>=nextTrace)
        {
            nextTrace=Environment.TickCount64+1000;
            var elapsed=System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            var test=WorldTransform.Transform(new Vector3D(10,5,-100),submitted);
            var native=____cameraComponent.WorldToProjected(in test);
            Log.Write($"MSW GPS submit={stamp} draw={drawn} view={submitted.Position} rotation={submitted.Orientation} fov={GunnerCamera.VerticalFov} viewport={viewport} nativePx={(1+native.X)*viewport.Width/2},{(1-native.Y)*viewport.Height/2} expectedPx={viewport.Project(new(10,5,-100))} hudUs={elapsed:F1}");
        }
    }
}
