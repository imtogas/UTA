using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UTA.Settings;

namespace UTA.Ui;

// Profile-local opt-in. Workspace and Capture run in separate processes.
// Never overwrite capture settings or the user's underlying custom palette.
internal static class Genesis
{
    static string Marker=>Path.Combine(SettingsStore.LocalDataDir,"new-genesis.theme");
    internal static bool Enabled {get;private set;}=File.Exists(Marker);
    internal static readonly ThemeSeed Seed=new("new-genesis",0x100D15,0x201923,0x302330,
        0x41323F,0xFFFFFF,0xC8BDCD,0xFF5474,0xFF91AD,0xD3BFFF,0xFF958F)
        {Mantle=0x151019,Crust=0x0D0C10};
    internal static void ApplyCapture(ResourceDictionary resources, AppearanceSettings appearance)
    {
        resources["UtaLogo"]=Logo;
        ThemeAccent.Apply(resources,Enabled?ThemePalette.From(Seed):ThemeChoice.Resolve(appearance));
    }
    internal static bool Sync()
    {
        bool next=File.Exists(Marker);
        if(next==Enabled)return false;
        Enabled=next;
        return true;
    }
    internal static void Select(bool enabled)
    {
        if(enabled){
            Directory.CreateDirectory(SettingsStore.LocalDataDir);
            File.WriteAllText(Marker,"New Genesis");
        }
        else File.Delete(Marker);
        Enabled=enabled;
        foreach(var (code,brush) in brushes)
            if(!brush.IsFrozen)brush.Color=ColorOf(code);
    }

    static readonly Dictionary<string,string> colors=new(){
        ["#1C1F24"]="#201923",["#90CEA1"]="#FFF0F4",["#3CBEC9"]="#FF7392",["#00B3E5"]="#CA99FF",
        ["#101114"]="#0D0C10",["#15171B"]="#141017",["#181A1E"]="#16111B",["#202328"]="#211A25",
        ["#1B1D22"]="#19171E",["#22252B"]="#231B28",["#23262C"]="#2A212F",["#232A32"]="#302330",
        ["#303238"]="#40323F",["#334051"]="#3D2B3E",["#343942"]="#453344",["#393D44"]="#453344",
        ["#354B49"]="#56253A",["#395052"]="#56253A",["#164337"]="#562034",["#15372F"]="#471828",
        ["#183A32"]="#471828",["#21413D"]="#512036",["#193331"]="#462134",
        ["#65DFB2"]="#FF5474",["#65E7B9"]="#FF809B",["#79EBC2"]="#FF97B1",
        ["#76EBC2"]="#FF90AB",["#B6F5EA"]="#FFE3EE",["#ADB2BD"]="#C3B8CA",
        ["#06241F"]="#200610",["#090E12"]="#0D0C10",["#102625"]="#230C18",
        ["#6B22BB93"]="#6BF43F5E",["#0022BB93"]="#00F43F5E",
        ["#75219C91"]="#75AB71CE",["#00219C91"]="#00AB71CE"
    };
    static Color ColorOf(string code)=>(Color)ColorConverter.ConvertFromString(Enabled?colors.GetValueOrDefault(code,code):code);
    [ThreadStatic] static Dictionary<string,SolidColorBrush>? cache;
    static Dictionary<string,SolidColorBrush> brushes=>cache??=new();
    internal static SolidColorBrush Brush(string code)
    {
        if(!colors.ContainsKey(code))return new(ColorOf(code));
        if(!brushes.TryGetValue(code,out var brush)||brush.IsFrozen)
            brushes[code]=brush=new(ColorOf(code));
        return brush;
    }
    static BitmapImage Artwork(string name)
    {
        var image=new BitmapImage(new Uri($"pack://application:,,,/UTA;component/Assets/Branding/{name}.png"));
        image.Freeze();return image;
    }
    static readonly Lazy<BitmapImage> stage=new(()=>Artwork("NewGenesis"));
    static readonly Lazy<ImageSource> classic=new(()=>Artwork("UTA-Mark"));
    internal static BitmapImage Stage=>stage.Value;
    internal static ImageSource Logo=>Enabled?split.Value:classic.Value;
    static readonly Lazy<ImageSource> split=new(()=>{
        // Original UTA-Symbol.svg contours, including the note cutout.
        var drawing=new DrawingGroup();
        using(var dc=drawing.Open()){
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(337,180,600,600));
            dc.DrawGeometry(Brushes.White,null,Geometry.Parse("M642.65 481 Q656 463 675.3 449 C752.8 388.8 816.8 347.8 873.5 243.7 C895.4 371 877.3 468.8 799.1 537.8 L866 646.9 C782.5 581.2 701.7 590.1 626.6 662 C594.5 693.1 565.5 732.6 542.3 775.9 C534.4 685.2 551.7 612.8 590.1 549.6 C615.5 549.6 645.2 516.1 642.65 481 Z"));
            dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(244,63,94)),null,Geometry.Parse("M406.1 322 C486 383.1 556 384.2 624 328 C670 290 711 235 741.6 183.3 C752 287 733 377 675.3 449.4 Q656 464 642.7 481.6 L642.7 382.3 Q675 383 699.3 410.2 C697.5 367.6 668 332.8 626.3 330.8 L626.3 465.8 C606.2 455.7 579.6 472.3 567.4 498 C558.2 518.2 561.9 541.2 580.7 548.4 C501.5 596 445.5 656 403.4 730 C375 598 401.1 513.3 477.8 437.3 Z"));
        }
        var image=new DrawingImage(drawing);image.Freeze();return image;
    });
    internal static void ApplyPlayer(ResourceDictionary resources)
    {
        foreach(var code in colors.Keys)resources["Uta"+code[1..]]=Brush(code);
        foreach(var code in new[]{"#6B22BB93","#0022BB93","#75219C91","#00219C91"})
            resources["Glow"+code[1..]]=ColorOf(code);
        resources["Mint"]=Brush("#65DFB2");
        resources["UtaLogo"]=Logo;
        resources["ComboBoxItemBackgroundSelected"]=Brush("#164337");
    }
}
