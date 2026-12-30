using MSW.Turrets;
using ModularShipWeapons.Core.Adapter;
using Keen.Game2.Client.UI.Library.Controls.ContentControls;
using System.Globalization;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Interactivity;
using Keen.Game2.Client.UI.TerminalScreen.ControlPanel.Views;
using System.Runtime.CompilerServices;
using Keen.Game2.Client.UI.TerminalScreen;
using Keen.Game2.Client.UI.TerminalScreen.ControlPanel;
using SE2Core;

namespace ModularShipWeapons.Game;

internal static class WeaponPanel
{
    private static Feature feature = null!;
    private static PropertyInfo pickerHex=null!,pickerColor=null!;
    private static FieldInfo middle=null!, right=null!;
    private static readonly MethodInfo? replace=typeof(ControlPanelViewModel).GetMethod("ReplaceSelection",BindingFlags.NonPublic|BindingFlags.Instance,null,[typeof(IEnumerable<IControlPanelItem>)],null);

    public static void Declare() => feature = Feature.Define("MSW control panel", f =>
    {

        const string picker="Keen.Game2.Client.UI.Library.Controls.ContentControls.ColorPicker";
        pickerHex=f.NeedProperty(picker,"HexColor")!;
        pickerColor=f.NeedProperty(picker,"ColorSRGB")!;
        middle=f.NeedField(typeof(ControlPanelScreen),"BlockControls")!;
        right=f.NeedField(typeof(ControlPanelScreen),"RightPanel")!;
        f.Postfix(typeof(ControlPanelLeftScreen),"OnLoaded",typeof(WeaponPanel),nameof(Loaded),args:[typeof(RoutedEventArgs)]);
        f.Postfix(typeof(TerminalScreen),"ShowSubScreen",typeof(WeaponPanel),nameof(Shown),args:[typeof(TerminalSubScreen)]);
    });

    private static readonly ConditionalWeakTable<ControlPanelScreen,View> views=new();

    private static void Loaded(ControlPanelLeftScreen __instance)
    {
        if(!ContentRegistration.TurretRequested || !LoaderInventory.NativePanel)return;
        if(__instance.GetVisualAncestors().OfType<ControlPanelScreen>().FirstOrDefault() is {} screen)
            Insert(screen);
        else Log.Write("MSW left panel loaded without a ControlPanelScreen ancestor");
    }

    private static void Shown(TerminalScreen __instance,TerminalSubScreen __0)
    {
        if(!ContentRegistration.TurretRequested || !LoaderInventory.NativePanel || __0==null || __0.Id!=TerminalScreenId.From(GridScreenMode.ControlPanel))return;
        Log.Write("MSW native Control Panel selected");
        Dispatcher.UIThread.Post(()=>feature.Run(()=>
        {
            var screen=__instance.GetVisualDescendants().OfType<ControlPanelScreen>().FirstOrDefault(s=>s.IsEffectivelyVisible);
            if(screen!=null)Insert(screen);
            else Log.Write("MSW Control Panel waiting for layout");
        }),DispatcherPriority.Loaded);
    }

    private static void Insert(ControlPanelScreen __instance)
    {
        if(views.TryGetValue(__instance,out var existing)){existing.Start();return;}
        if(middle.GetValue(__instance) is not UserControl {Content:Control} controls ||
           right.GetValue(__instance) is not UserControl {Content:Control} details)
        {
            Log.Write("MSW control panel layout unavailable");
            return;
        }
        var view=new View(__instance,controls,details);
        views.Add(__instance,view);
        view.Start();
    }

    // Share the native vertical viewport. Never reserve another row in the
    // outer star-sized grid: that squeezes SE2's controls above the viewport.
    private sealed class Region(UserControl host,Control content,bool first=false)
    {
        private ScrollViewer? viewport;
        private ContentControl? owner;
        private Control? original;
        private readonly StackPanel flow=new(){HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Top};
        private StackPanel? direct;
        private ScrollViewer? shared;
        private bool logged;

        private ScrollViewer? FindViewport() => host.GetVisualDescendants().OfType<ScrollViewer>()
            .Where(v=>v.IsEffectivelyVisible && v.Content is Control &&
                v.Bounds.Width>host.Bounds.Width*.5 && v.Bounds.Height>80 &&
                !v.GetVisualAncestors().TakeWhile(a=>a!=host).Any(a=>a is TextBox or ComboBox or ScrollViewer))
            .OrderByDescending(v=>v.Bounds.Height).FirstOrDefault();

        public void Show(bool active,bool reset=false)
        {
            if(!active){Detach();return;}
            if(owner==null)
            {
                var native=FindViewport();
                owner=(ContentControl?)native??host;
                if(owner.Content is not Control child){owner=null;return;}
                original=child;
                // Layout with no exposed scroll host (e.g. block information):
                // one shared scroller for the original content and added rows.
                if(native==null)
                    shared=new ScrollViewer {Content=flow,
                        HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                        VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto};
                viewport=native??shared!;
                try
                {
                    if(native!=null && child is StackPanel {Orientation:Orientation.Vertical} stack)
                    {
                        direct=stack;
                        if(first)stack.Children.Insert(0,content);
                        else stack.Children.Add(content);
                    }
                    else
                    {
                        owner.SetCurrentValue(ContentControl.ContentProperty,null);
                        owner.Presenter?.UpdateChild();
                        flow.Children.Add(first?content:child);
                        flow.Children.Add(first?child:content);
                        owner.SetCurrentValue(ContentControl.ContentProperty,(Control?)shared??flow);
                    }
                    if(!logged)
                    {
                        Log.Write($"MSW inspector {host.GetType().Name} shared viewport native={native!=null} content={child.GetType().Name}");
                        logged=true;
                    }
                }
                catch { Detach();throw; }
                reset=true;
            }
            var width=viewport!.Viewport.Width;
            if(width<=0)width=host.Bounds.Width;
            if(width>60 && host.Bounds.Width>60)
                content.MaxWidth=Math.Min(width,host.Bounds.Width)-content.Margin.Left-content.Margin.Right;
            if(reset)viewport.Offset=default;
        }
        private void Detach()
        {
            if(owner==null)return;
            if(viewport!=null)viewport.Offset=default;
            if(direct!=null)
            {
                direct.Children.Remove(content);
                direct=null;
                owner=null;
                original=null;
                viewport=null;
                return;
            }
            var restore=owner.Content==null || ReferenceEquals(owner.Content,(Control?)shared??flow);
            if(restore)
            {
                owner.SetCurrentValue(ContentControl.ContentProperty,null);
                owner.Presenter?.UpdateChild();
            }
            flow.Children.Clear();
            if(shared!=null)shared.Content=null;
            if(restore)owner.SetCurrentValue(ContentControl.ContentProperty,original);
            owner=null;
            original=null;
            viewport=shared=null;
        }
    }

    private static Grid PropertyRow(string caption,Control widget)
    {
        var row=new Grid {ColumnDefinitions=new("45*,55*"),MinHeight=44};
        var label=Text(caption,23);
        label.Margin=new Thickness(0,0,10,0);
        row.Children.Add(label);
        widget.MinWidth=0;
        widget.HorizontalAlignment=HorizontalAlignment.Stretch;
        widget.VerticalAlignment=VerticalAlignment.Center;
        Grid.SetColumn(widget,1);
        row.Children.Add(widget);
        return row;
    }

    private sealed class StepButton(Action step) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged {add{} remove{}}
        public bool CanExecute(object? parameter)=>true;
        public void Execute(object? parameter)=>feature.Run(step);
    }

    private static TextBlock Text(string value,double size=16) =>
        new() {Text=value,FontSize=size,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};

    private static Button ActionButton(string label,Action action)
    {
        var button=new Button{Content=label,MinHeight=36,Padding=new Thickness(14,6)};
        button.Click+=(_,_)=>feature.Run(action);
        return button;
    }

    // Numeric entry is checked again by the authoritative request handler.
    private sealed class Number
    {
        private readonly SliderControl slider;
        private readonly TextBox field=new(){MinWidth=0,MaxLength=10,IsVisible=false};
        private double saved;
        private bool updating;
        private double step;
        public event Action? Edited;
        private void Commit(double value)
        {
            Set(value);
            Edited?.Invoke();
        }
        internal Number(StackPanel stack,string caption,double low,double high,double step)
        {
            this.step=step;
            slider=new SliderControl{Minimum=low,Maximum=high,TickFrequency=step,Increment=step,Rounding=step==1?0:2,IsSnapToTickEnabled=true};
            slider.DecrementCommand=new StepButton(()=>Commit(Math.Max(slider.Minimum,slider.Value-this.step)));
            slider.IncrementCommand=new StepButton(()=>Commit(Math.Min(slider.Maximum,slider.Value+this.step)));
            var input=new Grid();
            input.Children.Add(slider);
            input.Children.Add(field);
            stack.Children.Add(PropertyRow(caption,input));
            ToolTip.SetTip(slider,"Right-click to type a value");
            slider.AddHandler(Avalonia.Input.InputElement.PointerPressedEvent,(_,e)=>
            {
                if(!e.GetCurrentPoint(slider).Properties.IsRightButtonPressed)return;
                e.Handled=true;
                field.IsVisible=true;
                slider.IsVisible=false;
                field.Focus();
                field.SelectAll();
            },RoutingStrategies.Tunnel,true);
            void Finish(bool cancel)
            {
                if(!field.IsVisible)return;
                var typed=TryRead(out var value);
                field.IsVisible=false;
                slider.IsVisible=true;
                if(cancel || !typed)Set(saved); else Commit(value);
            }
            field.KeyDown+=(_,e)=>
            {
                if(e.Key is Avalonia.Input.Key.Enter or Avalonia.Input.Key.Escape)
                {
                    e.Handled=true;
                    Finish(e.Key==Avalonia.Input.Key.Escape);
                }
            };
            field.LostFocus+=(_,_)=>Finish(false);
            slider.PropertyChanged+=(_,e)=>
            {
                if(!updating && e.Property==SliderControl.ValueProperty)
                    Commit(Math.Clamp(Math.Round(slider.Value/this.step)*this.step,slider.Minimum,slider.Maximum));
            };
        }
        public void Range(double low,double high,double increment)
        {
            if(slider.Minimum==low && slider.Maximum==high && step==increment)return;
            updating=true;
            try
            {
                step=increment;
                slider.Minimum=low;
                slider.Maximum=high;
                slider.TickFrequency=slider.Increment=increment;
                slider.Rounding=increment==1?0:2;
            }
            finally { updating=false; }
        }

        public void Set(double value,double? high=null)
        {
            updating=true;
            saved=value;
            if(high.HasValue) slider.Maximum=high.Value;
            slider.Value=value;
            field.Text=value.ToString("0.###",CultureInfo.InvariantCulture);
            updating=false;
        }
        private bool TryRead(out double value) =>
            double.TryParse(field.Text,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out value) && value>=slider.Minimum && value<=slider.Maximum &&
                Math.Abs(value/step-Math.Round(value/step))<1e-6;
        public double Value => TryRead(out double v)?v:double.NaN;
        // Losing an extension keeps the existing geometry. A new unsupported value
        // is still rejected, and the slider cannot move beyond the current limit.
        public double RetainedLength(float existing) => existing>slider.Maximum &&
            field.Text==existing.ToString("0.###",CultureInfo.InvariantCulture)?existing:Value;
    }

    // The game switch is internal. Use its own template and two-state property.
    private sealed class NativeSwitch
    {
        private static readonly Type Kind=typeof(SliderControl).Assembly.GetType(
            "Keen.Game2.Client.UI.Library.Controls.ContentControls.Switch",true)!;
        private static readonly PropertyInfo Checked=Kind.GetProperty("IsChecked")!;
        internal readonly Control Widget=(Control)Activator.CreateInstance(Kind)!;
        internal bool IsChecked
        {
            get=>Checked.GetValue(Widget) is true;
            set=>Checked.SetValue(Widget,value);
        }
    }

    private sealed class View
    {
        private readonly ControlPanelScreen screen;
        private readonly Region settings,details;
        private readonly TextBlock title=Text("",18);
        private readonly Button parent;
        private readonly Dictionary<long,ControlPanelEntityViewModel> visited=new();
        private readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(350)};
        private readonly StackPanel editor=new(){Spacing=14,Margin=new Thickness(16,8,32,12)};
        private readonly TextBox name=new(){MaxLength=48,Watermark="Weapon name"};
        // The same templated control as vanilla HSV properties. Setting HexColor
        // also synchronizes the hue, saturation and value sliders on selection.
        private readonly Control tracer=(Control)Activator.CreateInstance(pickerColor.DeclaringType!)!;
        private uint TracerRgb
        {
            get
            {
                var color=(Keen.VRage.Library.Mathematics.ColorSRGB)pickerColor.GetValue(tracer)!;
                return (uint)(color.R<<16 | color.G<<8 | color.B);
            }
            set=>pickerHex.SetValue(tracer,$"#{value:X6}");
        }
        private readonly NativeSwitch enabled=new(),stabilized=new();
        private readonly TextBlock essentials=Text("",19);
        private readonly TextBlock inspector=Text(""),status=Text("");
        private readonly Number gauge,length,traverse,elevation,min,max,arc,yaw,pitch;
        private ControlPanelViewModel? model;
        private PanelRow? current;
        private PanelBinding? binding;
        private bool populating;
        private readonly Avalonia.Controls.Primitives.ToggleButton mode=new(){MinHeight=40,
            HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(2)};
        private readonly Border burst=Segment("Burst"),sustained=Segment("Sustained");
        private FireMode? requestedMode;
        private long modeUntil;
        private static Border Segment(string label)=>new()
        {
            Padding=new Thickness(4,6),CornerRadius=new CornerRadius(3),
            Child=new TextBlock{Text=label,FontSize=17,HorizontalAlignment=HorizontalAlignment.Center}
        };
        private void ShowMode(FireMode? value)
        {
            mode.IsEnabled=value.HasValue;
            mode.IsChecked=value==FireMode.Sustained;
            burst.Background=value==FireMode.Burst?Brushes.Teal:Brushes.Transparent;
            sustained.Background=value==FireMode.Sustained?Brushes.Teal:Brushes.Transparent;
        }

        private string? loggedNetwork;
        private TerminalScreenViewModel? Terminal=>screen.GetVisualAncestors().OfType<TerminalScreen>().FirstOrDefault()?.ViewModel;

        private static readonly Dictionary<Guid,Guid> definitions=BuildDefinitions();
        private static Dictionary<Guid,Guid> BuildDefinitions()
        {
            var map=new Dictionary<Guid,Guid>();
            foreach(var id in ModuleCatalog.ById.Keys.Append(BlockRecipe.Spine))
            {
                var slots=BlockRecipe.Slots(id);
                map[slots[1]]=map[slots[4]]=id;
            }
            return map;
        }

        public View(ControlPanelScreen owner,UserControl controls,UserControl info)
        {
            screen=owner;
            var summary=new StackPanel {Spacing=8,Margin=new Thickness(12,8,24,12)};
            summary.Children.Add(title);
            summary.Children.Add(essentials);
            parent=ActionButton("Select firing piece",Navigate);
            summary.Children.Add(parent);
            summary.Children.Add(inspector);
            details=new(info,summary,first:true);
            settings=new(controls,editor,first:true);
            var buttons=new WrapPanel();
            buttons.Children.Add(ActionButton("Take control",()=>Submit("control")));
            buttons.Children.Add(ActionButton("Return to rest",()=>Submit("rest")));
            editor.Children.Add(buttons);
            var choices=new Grid{ColumnDefinitions=new("*,*")};
            choices.Children.Add(burst);
            Grid.SetColumn(sustained,1);
            choices.Children.Add(sustained);
            mode.Content=choices;
            mode.Click+=(_,_)=>feature.Run(()=>
            {
                var next=mode.IsChecked==true?FireMode.Sustained:FireMode.Burst;
                if(Submit("apply",next))
                {
                    requestedMode=next;
                    modeUntil=Environment.TickCount64+1800;
                }
                ShowMode(requestedMode??current?.Mode);
            });
            editor.Children.Add(PropertyRow("Fire mode",mode));
            status.MinHeight=22;
            editor.Children.Add(status);
            editor.Children.Add(PropertyRow("Weapon name",name));
            void Toggle(string caption,NativeSwitch toggle)=>editor.Children.Add(PropertyRow(caption,toggle.Widget));
            Toggle("Weapon enabled",enabled);
            Toggle("World stabilization",stabilized);
            // Match the sliders when closed. The native light editor needs up to
            // 457 units when open, so let it borrow unused label space.
            var pickerHost=new Grid();
            pickerHost.Children.Add(tracer);
            var pickerRow=PropertyRow("Tracer color",pickerHost);
            var labelColumn=pickerRow.ColumnDefinitions[0];
            var sliderLabelWidth=labelColumn.Width;
            // A capped, stretched Avalonia control centers itself. Anchor the
            // expanded picker to the slider edge as the available width changes.
            bool expanded=false;
            void FitPicker()
            {
                tracer.HorizontalAlignment=expanded?HorizontalAlignment.Right:HorizontalAlignment.Stretch;
                tracer.Width=expanded?Math.Min(457,pickerHost.Bounds.Width):double.NaN;
            }
            pickerHost.SizeChanged+=(_,e)=>
            {
                if(expanded && e.WidthChanged)FitPicker();
            };
            tracer.PropertyChanged+=(_,e)=>
            {
                if(e.Property.Name!="IsExpanded")return;
                expanded=e.NewValue is true;
                labelColumn.Width=expanded?GridLength.Auto:sliderLabelWidth;
                FitPicker();
            };
            editor.Children.Add(pickerRow);
            var profile=TurretProfile.Standard;
            var panel=profile.Panel;
            gauge=new(editor,"Gauge (mm)",profile.Barrel.MinGauge,profile.Barrel.MaxGauge,profile.Barrel.GaugeStep);
            length=new(editor,"Length (m)",profile.Barrel.MinLength,profile.Barrel.BaseLimit,profile.Barrel.Step);

            traverse=new(editor,"Base traverse (°/s)",1,panel.MaxTraverse,.1);
            elevation=new(editor,"Base elevation (°/s)",1,panel.MaxElevation,.1);
            min=new(editor,"Minimum (°)",panel.MinPitch,panel.MaxPitch,.1);
            max=new(editor,"Maximum (°)",panel.MinPitch,panel.MaxPitch,.1);
            arc=new(editor,"Yaw span (°)",1,360,.1);
            yaw=new(editor,"Rest yaw (°)",-180,180,.1);
            pitch=new(editor,"Rest elevation (°)",panel.MinPitch,panel.MaxPitch,.1);
            editor.Children.Add(Text("Right-click a slider to type a value. Changes save automatically.",14));
            void Edited()
            {
                if(!populating && binding!=null)feature.Run(()=>Submit("apply"));
            }
            foreach(var number in new[]{gauge,length,traverse,elevation,min,max,arc,yaw,pitch})
                number.Edited+=Edited;
            name.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Edited();};
            foreach(var toggle in new[]{enabled,stabilized})
                toggle.Widget.PropertyChanged+=(_,e)=>{if(e.Property.Name=="IsChecked")Edited();};
            tracer.PropertyChanged+=(_,e)=>{if(e.Property.Name=="ColorSRGB")Edited();};
            timer.Tick+=(_,_)=>
            {
                if(!feature.On){Stop();return;}
                if(screen.IsEffectivelyVisible)feature.Run(()=>Refresh(false));
                else if(model!=null)Bind(null);
            };
            screen.AttachedToVisualTree+=(_,_)=>feature.Run(Start);
            screen.DetachedFromVisualTree+=(_,_)=>Stop();
        }
        public void Start()
        {
            if(timer.IsEnabled)return;
            timer.Start();
            Refresh(true);
        }
        private void Stop()
        {
            timer.Stop();
            Bind(null);
            Clear();
        }
        private void Bind(ControlPanelViewModel? next)
        {
            if(ReferenceEquals(model,next))return;
            if(model!=null)model.BlockTerminalSelection.CollectionChanged-=Changed;
            visited.Clear();
            model=next;
            if(model!=null)model.BlockTerminalSelection.CollectionChanged+=Changed;
            Clear();
        }
        private void Changed(object? sender,System.Collections.Specialized.NotifyCollectionChangedEventArgs args)
            =>feature.Run(Clear);
        private void Clear()
        {
            binding=null;
            requestedMode=null;
            current=null;
            PanelBridge.Select(0);
            details.Show(false);
            settings.Show(false);
            status.Text="";
        }
        private ControlPanelEntityViewModel? Selected =>
            model?.BlockTerminalSelection is {Count:1} items ? items[0] as ControlPanelEntityViewModel:null;

        private void Navigate()
        {
            if(current==null || model==null || !visited.TryGetValue(current.Parent,out var target) ||
               !model.Tree.Blocks.Contains(target))return;
            replace!.Invoke(model,new object[]{new IControlPanelItem[]{target}});
        }

        private PanelRow? Resolve()
        {
            if(Selected is not {} selected)return null;
            var rows=PanelBridge.ForTerminal(Terminal?.Interacted);
            var composite=selected.Model.Composite;
            Guid definition=composite!=null?definitions.GetValueOrDefault(composite.Guid):Guid.Empty;
            var location=NativeSelection.Resolve(selected.Model.EntityId);
            int count=location!=null || definition==Guid.Empty ? 0 : model?.Tree.Blocks?.Count(b=>
                b.Model.Composite is {} c && definitions.GetValueOrDefault(c.Guid)==definition)??0;
            int index=InspectorSelection.NativeIndex(rows,definition,location,count,
                static r=>r.Definition,static r=>r.Location);
            return index<0?null:rows[index];
        }
        private void Refresh(bool force)
        {
            Bind(screen.DataContext as ControlPanelViewModel);
            var row=Resolve();
            if(row==null || Selected is not {} selected){if(current!=null)Clear();return;}
            bool changed=row.Id!=current?.Id;
            bool reset=force || changed || binding==null ||
                (row.Settings!=current?.Settings && row.Settings!=binding.Accepted);
            bool limitChanged=current?.MaxLength!=row.MaxLength;
            var network=row.Diagnostic;
            if(changed || row.Settings!=null && network!=loggedNetwork)
            {
                loggedNetwork=network;
                Log.Write($"MSW native inspector {row.Label} grid={row.Location.Grid} {network}");
            }
            current=row;
            visited[row.Id]=selected;
            PanelBridge.Select(row.Id);
            title.Text=row.Label;

            essentials.Text=row.Summary;
            essentials.IsVisible=row.Summary.Length>0;
            inspector.Text=row.Info;
            parent.IsVisible=replace!=null && row.Parent!=row.Id && visited.ContainsKey(row.Parent);
            settings.Show(row.Settings!=null,changed);
            details.Show(true,changed);
            if(row.Settings is not {} s)return;
            if(changed || row.Mode==requestedMode || Environment.TickCount64>=modeUntil)requestedMode=null;
            ShowMode(requestedMode??row.Mode);
            if(reset)binding=new(row.Id,s);
            status.Text=binding!.Message;
            populating=true;
            try
            {
                if(reset)
                {
                    var profile=row.Profile;
                    var panel=profile.Panel;
                    gauge.Range(profile.Barrel.MinGauge,profile.Barrel.MaxGauge,profile.Barrel.GaugeStep);
                    length.Range(profile.Barrel.MinLength,row.MaxLength,profile.Barrel.Step);
                    traverse.Range(1,panel.MaxTraverse,.1);
                    elevation.Range(1,panel.MaxElevation,.1);
                    min.Range(panel.MinPitch,panel.MaxPitch,.1);
                    max.Range(panel.MinPitch,panel.MaxPitch,.1);
                    pitch.Range(panel.MinPitch,panel.MaxPitch,.1);
                }
                if(reset || limitChanged)length.Set(s.Length,row.MaxLength);
                if(!reset)return;
                name.Text=s.Name;
                enabled.IsChecked=s.Enabled;
                stabilized.IsChecked=s.Stabilized;
                TracerRgb=s.TracerRgb;
                gauge.Set(s.Gauge);
                traverse.Set(s.Traverse);
                elevation.Set(s.Elevation);
                min.Set(s.MinPitch);
                max.Set(s.MaxPitch);
                arc.Set(s.Arc);
                yaw.Set(s.RestYaw);
                pitch.Set(s.RestPitch);
            }
            finally {populating=false;}
        }

        private bool Submit(string action,FireMode? fireMode=null)
        {
            if(populating || binding is not {} owner || current?.Settings is not {} s ||
               current.Id!=owner.Id || PanelBridge.Selected!=owner.Id)return false;
            var requestedLength=length.RetainedLength(s.Length);
            if(string.IsNullOrWhiteSpace(name.Text) || !double.IsFinite(gauge.Value+requestedLength+
               traverse.Value+elevation.Value+min.Value+max.Value+arc.Value+yaw.Value+pitch.Value))
            {
                status.Text=owner.Message="Check name and numeric limits.";
                return false;
            }
            var draft=s with {Name=name.Text.Trim(),Enabled=enabled.IsChecked,TracerRgb=TracerRgb,
                Gauge=(int)gauge.Value,Length=(float)requestedLength,Traverse=traverse.Value,
                Elevation=elevation.Value,MinPitch=min.Value,MaxPitch=max.Value,Arc=arc.Value,
                RestYaw=yaw.Value,RestPitch=pitch.Value,Stabilized=stabilized.IsChecked};
            if(!draft.Valid)
            {
                status.Text=owner.Message="Check arc, elevation limits and rest position.";
                return false;
            }
            if(action=="control")
            {
                if(!draft.Enabled){status.Text=owner.Message="Enable the turret first";return false;}
                if(Resolve()?.Id!=owner.Id)return false;
                var terminal=Terminal;
                if(terminal==null){status.Text="Close unavailable. Reopen the Control Panel.";return false;}
                terminal.Close();
                if(terminal.ClosingCanceled)return false;
            }
            PanelBridge.Request(new(owner,action,draft,fireMode,Environment.TickCount64));
            if(binding==owner)status.Text=owner.Message;
            return true;

        }
    }
}
