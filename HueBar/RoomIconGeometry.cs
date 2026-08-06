using HueBar.Core;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace HueBar;

/// <summary>
/// The artwork behind <see cref="RoomIcon"/>, as vector path data.
///
/// <para>Icons are from Google's Material Symbols (Rounded), licensed Apache 2.0 — see
/// THIRD-PARTY-NOTICES.md. They are inlined as paths rather than shipped as a font on purpose:
/// this app is unpackaged, and a font asset would have to survive <c>dotnet publish</c> and be
/// resolvable through <c>ms-appx:///</c> and the compiled resource index — the same pipeline that
/// already dropped <c>HueBar.pri</c> silently and shipped an unstyled app. Path data is compiled
/// into the assembly, so there is nothing left to lose on the way out.</para>
///
/// <para>This is content, not chrome. WinUI still owns the icon column, its alignment, the
/// tint and every other menu metric; all that is supplied here is the shape to draw in it.</para>
/// </summary>
internal static class RoomIconGeometry
{
    /// <summary>Material draws on a 960×960 grid with the origin at the *bottom* left, so every
    /// path has negative Y. Fluent icon slots are 16×16 with Y growing downward.</summary>
    private const double MaterialGrid = 960;

    /// <summary>Matches the size Segoe Fluent Icons render at in a menu row, so a room icon and a
    /// system icon sitting in the same column come out the same size. This is the one metric this
    /// file picks, and it is a property of the artwork, not an imitation of a system measurement.</summary>
    private const double IconSize = 16;

    private static readonly Dictionary<RoomIcon, string> Paths = new()
    {
        // Material Symbols Rounded "bed"
        [RoomIcon.Bed] =
            "M80-240v-200q0-27 11-49t29-39v-112q0-50 35-85t85-35h160q23 0 43 8.5t37 23.5q17-15 37-23.5t43-8.5h160q50 0 85 35t35 85v112q18 17 29 39t11 49v200q0 17-11.5 28.5T840-200q-17 0-28.5-11.5T800-240v-40H160v40q0 17-11.5 28.5T120-200q-17 0-28.5-11.5T80-240Zm440-320h240v-80q0-17-11.5-28.5T720-680H560q-17 0-28.5 11.5T520-640v80Zm-320 0h240v-80q0-17-11.5-28.5T400-680H240q-17 0-28.5 11.5T200-640v80Zm-40 200h640v-80q0-17-11.5-28.5T760-480H200q-17 0-28.5 11.5T160-440v80Zm640 0H160h640Z",
        // Material Symbols Rounded "bathtub"
        [RoomIcon.Bathtub] =
            "M280-600q-33 0-56.5-23.5T200-680q0-33 23.5-56.5T280-760q33 0 56.5 23.5T360-680q0 33-23.5 56.5T280-600ZM200-80q-17 0-28.5-11.5T160-120q-33 0-56.5-23.5T80-200v-200q0-17 11.5-28.5T120-440h80v-30q0-38 26-64t64-26q20 0 37 8t31 22l56 62q8 8 15.5 15t16.5 13h274v-326q0-14-10-24t-24-10q-6 0-11.5 2.5T664-790l-50 50q5 17 2 33.5T604-676L494-788q14-9 30-11.5t32 3.5l50-50q16-16 36.5-25t43.5-9q48 0 81 33t33 81v326h40q17 0 28.5 11.5T880-400v200q0 33-23.5 56.5T800-120q0 17-11.5 28.5T760-80H200Zm-40-120h640v-160H160v160Zm0 0h640-640Z",
        // Material Symbols Rounded "fork_spoon"
        [RoomIcon.ForkSpoon] =
            "M280-80q-17 0-28.5-11.5T240-120v-326q-54-14-87-57t-33-97v-240q0-17 11.5-28.5T160-880q17 0 28.5 11.5T200-840v200h40v-200q0-17 11.5-28.5T280-880q17 0 28.5 11.5T320-840v200h40v-200q0-17 11.5-28.5T400-880q17 0 28.5 11.5T440-840v240q0 54-33 97t-87 57v326q0 17-11.5 28.5T280-80Zm400 0q-17 0-28.5-11.5T640-120v-341q-54-18-87-75.5T520-667q0-89 47-151t113-62q66 0 113 62.5T840-666q0 73-33 130t-87 75v341q0 17-11.5 28.5T680-80Z",
        // Material Symbols Rounded "chair"
        [RoomIcon.Chair] =
            "M200-120q-17 0-28.5-11.5T160-160v-40q-50 0-85-35t-35-85v-200q0-50 35-85t85-35v-80q0-50 35-85t85-35h400q50 0 85 35t35 85v80q50 0 85 35t35 85v200q0 50-35 85t-85 35v40q0 17-11.5 28.5T760-120q-17 0-28.5-11.5T720-160v-40H240v40q0 17-11.5 28.5T200-120Zm-40-160h640q17 0 28.5-11.5T840-320v-200q0-17-11.5-28.5T800-560q-17 0-28.5 11.5T760-520v160H200v-160q0-17-11.5-28.5T160-560q-17 0-28.5 11.5T120-520v200q0 17 11.5 28.5T160-280Zm120-160h400v-80q0-27 11-49t29-39v-112q0-17-11.5-28.5T680-760H280q-17 0-28.5 11.5T240-720v112q18 17 29 39t11 49v80Zm200 0Zm0 160Zm0-80Z",
        // Material Symbols Rounded "tv"
        [RoomIcon.Tv] =
            "M160-200q-33 0-56.5-23.5T80-280v-480q0-33 23.5-56.5T160-840h640q33 0 56.5 23.5T880-760v480q0 33-23.5 56.5T800-200H640v40q0 17-11.5 28.5T600-120H360q-17 0-28.5-11.5T320-160v-40H160Zm0-80h640v-480H160v480Zm0 0v-480 480Z",
        // Material Symbols Rounded "kitchen"
        [RoomIcon.Kitchen] =
            "M360-640q-17 0-28.5-11.5T320-680v-40q0-17 11.5-28.5T360-760q17 0 28.5 11.5T400-720v40q0 17-11.5 28.5T360-640Zm0 360q-17 0-28.5-11.5T320-320v-120q0-17 11.5-28.5T360-480q17 0 28.5 11.5T400-440v120q0 17-11.5 28.5T360-280ZM240-80q-33 0-56.5-23.5T160-160v-640q0-33 23.5-56.5T240-880h480q33 0 56.5 23.5T800-800v640q0 33-23.5 56.5T720-80H240Zm0-80h480v-360H240v360Zm0-440h480v-200H240v200Z",
        // Material Symbols Rounded "desk"
        [RoomIcon.Desk] =
            "M80-280v-360q0-33 23.5-56.5T160-720h640q33 0 56.5 23.5T880-640v360q0 17-11.5 28.5T840-240q-17 0-28.5-11.5T800-280v-40H640v40q0 17-11.5 28.5T600-240q-17 0-28.5-11.5T560-280v-360H160v360q0 17-11.5 28.5T120-240q-17 0-28.5-11.5T80-280Zm560-280h160v-80H640v80Zm0 160h160v-80H640v80Z",
        // Material Symbols Rounded "wall_lamp"
        [RoomIcon.WallLamp] =
            "M160-120q-17 0-28.5-11.5T120-160v-160q0-17 11.5-28.5T160-360q17 0 28.5 11.5T200-320v160q0 17-11.5 28.5T160-120Zm174-400h372l-72-240H406l-72 240Zm0 0h372-372Zm-54 320q-17 0-28.5-11.5T240-240q0-17 11.5-28.5T280-280h160q17 0 28.5-11.5T480-320v-120H280q-20 0-32-15.5t-6-35.5l96-320q4-13 14-21t24-8h288q14 0 24 8t14 21l96 320q6 20-6 35.5T760-440H560v120q0 50-35 85t-85 35H280Z",
        // Material Symbols Rounded "checkroom"
        [RoomIcon.Checkroom] =
            "M240-240h480L480-420 240-240Zm185-444q-5 11-14.5 18t-22.5 7q-17 0-28.5-11.5T348-699q0-5 .5-8.5t2.5-7.5q17-38 52-61.5t77-23.5q58 0 99 40.5t41 98.5q0 47-27.5 84T520-526v36l344 258q8 5 12 13.5t4 18.5q0 17-11.5 28.5T840-160H120q-17 0-28.5-11.5T80-200q0-10 4-18.5T96-232l344-258v-70q0-17 12-28.5t29-11.5q25 0 42-18t17-43q0-25-17.5-42T480-720q-18 0-33 9.5T425-684Z",
        // Material Symbols Rounded "garage"
        [RoomIcon.Garage] =
            "M160-80q-33 0-56.5-23.5T80-160v-640q0-33 23.5-56.5T160-880h640q33 0 56.5 23.5T880-800v640q0 33-23.5 56.5T800-80H160Zm0-80h640v-640H160v640Zm200-240q-17 0-28.5-11.5T320-440q0-17 11.5-28.5T360-480q17 0 28.5 11.5T400-440q0 17-11.5 28.5T360-400Zm240 0q-17 0-28.5-11.5T560-440q0-17 11.5-28.5T600-480q17 0 28.5 11.5T640-440q0 17-11.5 28.5T600-400ZM240-220q17 0 28.5-11.5T280-260v-40h400v40q0 17 11.5 28.5T720-220q17 0 28.5-11.5T760-260v-243q0-7-1-13.5t-3-12.5l-54-157q-8-24-29-39t-47-15H334q-26 0-47 15t-29 39l-54 157q-2 6-3 12.5t-1 13.5v243q0 17 11.5 28.5T240-220Zm66-360 28-80h292l28 80H306ZM160-800v640-640Zm120 420v-120h400v120H280Z",
        // Material Symbols Rounded "laundry"
        [RoomIcon.Laundry] =
            "m195-588 125-69v237q-21 2-41 6.5T240-401v-120l-41 22q-14 8-30 3.5T145-514L65-653q-8-14-3.5-30.5T80-708l199-115q12-7 25-12t27-5q14 0 24 8.5t15 21.5q14 38 36.5 64t73.5 26q51 0 73.5-26t36.5-64q5-13 15.5-21.5T630-840q14 0 26.5 5t24.5 12l199 115q14 8 18 24t-4 30l-79 140q-8 14-24 18.5t-30-3.5l-41-22v192l-63 55q-4 3-8 5.5t-9 4.5v-393l125 69 40-70-153-89q-24 49-70.5 78T480-640q-55 0-101.5-29T308-747l-154 89 41 70Zm285-52ZM160-215q-11-13-9.5-29.5T165-272l56-48q23-20 52.5-30.5T335-361q32 0 61 10.5t52 30.5l116 99q12 10 28.5 15.5T626-200q18 0 33.5-5t27.5-16l56-48q13-11 29.5-10t27.5 14q11 13 9.5 29.5T795-208l-56 48q-23 20-52 30t-61 10q-32 0-61.5-10T512-160l-116-99q-12-10-27.5-15.5T335-280q-17 0-33.5 5.5T273-259l-57 48q-13 11-29 10t-27-14Z",
        // Material Symbols Rounded "nest_cam_floodlight"
        [RoomIcon.NestCamFloodlight] =
            "M640-584 535-688q-34-34-79-53t-93-19q-65 0-120.5 33T160-649q27-45 82.5-78T363-760q48 0 93 19t79 53l105 104ZM0-240v-720h80q33 0 56.5 23.5T160-880v68q32-50 85-79t116-29h199q33 0 56.5 23.5T640-840v256l36 37q23 23 23 57t-23 57L446-204q-23 23-57 23t-57-23L191-345q-9-9-16.5-18T160-383v63q0 33-23.5 56.5T80-240H0Zm361-600q-60 0-105.5 41.5T202-698q32-27 74-44.5t87-17.5q48 0 93 19t79 53l25 24v-176H361ZM200-517q0 32 12.5 62t35.5 53l141 142 231-230-141-142q-23-23-53.5-35.5T363-680q-68 0-115.5 48.5T200-517Zm600 197H680v-80h120v80ZM688-136l-84-84 56-56 84 84-56 56ZM480-80v-120h80v120h-80Zm-74-393Z",
    };

    /// <summary>
    /// A fresh <see cref="PathIcon"/> for <paramref name="icon"/>, or <c>null</c> if there is no
    /// artwork for it. Always a new instance: an icon is a <c>UIElement</c>, and one cannot sit in
    /// two menu items at once.
    /// </summary>
    public static PathIcon? For(RoomIcon icon)
    {
        if (!Paths.TryGetValue(icon, out var data))
            return null;

        var geometry = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), data);

        // Scale 960 → 16, then push down by a full icon height to bring Material's negative-Y
        // artwork into the positive quadrant. Order matters: translating first would move the
        // shape by 16 units of *Material* space, which is a rounding error rather than a flip.
        var transform = new TransformGroup();
        transform.Children.Add(new ScaleTransform
        {
            ScaleX = IconSize / MaterialGrid,
            ScaleY = IconSize / MaterialGrid,
        });
        transform.Children.Add(new TranslateTransform { Y = IconSize });
        geometry.Transform = transform;

        // No Foreground: the menu's own brush is what makes these follow light, dark and high
        // contrast without this file knowing any colors.
        return new PathIcon { Data = geometry };
    }
}

