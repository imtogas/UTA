using System.IO.Compression;
using System.Windows;
using Microsoft.Win32;

namespace UTA.Player;

internal sealed record TrackSelection(string Path,long Stamp)
{
    public Dictionary<string,string> Options {get;init;}=new();
    public List<string> External {get;init;}=[];
}

// The same filename in another release is not evidence that subtitle offsets match.
internal sealed class TrackStore(string folder)
{
    readonly string file=Path.Combine(folder,"tracks.json");
    public TrackSelection Load(string path)
    {
        long stamp=File.Exists(path)?File.GetLastWriteTimeUtc(path).Ticks:0;
        return LocalFiles.Read<List<TrackSelection>>(file).FirstOrDefault(x=>x.Stamp==stamp &&
            x.Path.Equals(path,StringComparison.OrdinalIgnoreCase)) ?? new(path,stamp);
    }
    public void Save(TrackSelection selection)
    {
        if(selection.Stamp==0)return;
        var items=LocalFiles.Read<List<TrackSelection>>(file);
        items.RemoveAll(s=>s.Path.Equals(selection.Path,StringComparison.OrdinalIgnoreCase));
        items.Insert(0,selection);
        LocalFiles.Write(file,items.Take(500));
    }
}

public partial class PlayerWindow
{
    readonly List<string> extracted=[];
    void AddSub(string path)
    {
        if(!path.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)){engine?.AddSubtitle(path);return;}
        try
        {
            using var archive=ZipFile.OpenRead(path);
            var entries=archive.Entries.Where(e=>Path.GetExtension(e.Name).ToLowerInvariant() is ".ass" or ".ssa" or ".srt" or ".vtt" or ".smi" or ".lrc").ToArray();
            if(entries.Length==0){Note(L("لا توجد ترجمة نصية مدعومة","No supported text subtitles"));return;}
            if(entries.Length==1){ Extract(entries[0].FullName);return; }
            if(mini)Mini();
            pane="zip";Side.Visibility=Visibility.Visible;SideTitle.Text=L("اختيار ترجمة","Choose subtitle");
            SettingsTarget.Children.Clear();Scroll.ScrollToTop();
            foreach(var entry in entries.Take(500))
            {
                string key=entry.FullName;
                Row(key,()=>{Extract(key);Switch("tracks");});
            }
            void Extract(string key)
            {
                using var zip=ZipFile.OpenRead(path);
                var entry=zip.GetEntry(key)??throw new InvalidDataException();
                if(entry.Length>16*1024*1024)throw new InvalidDataException("Subtitle > 16 MiB");
                string target=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+Path.GetExtension(entry.Name));
                using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    extracted.Add(target);
                    using var input=entry.Open();
                    byte[] buffer=new byte[32768];
                    int n;
                    while((n=input.Read(buffer))>0)
                    {
                        if(output.Length+n>16*1024*1024)throw new InvalidDataException();
                        output.Write(buffer,0,n);
                    }
                }
                engine?.AddSubtitle(target);
            }
        }
        catch(Exception e) when(e is InvalidDataException or IOException or UnauthorizedAccessException){Error(e.Message);}
    }
    void SetSubtitlePrefs()
    {
        string paths="sub;subs;Subs;Subtitles;subtitles";
        if(prefs.SubtitleFolder.Length>0)paths+=";"+prefs.SubtitleFolder;
        if(prefs.SubtitleFolder.Length>0)engine?.Set("sub-file-paths",paths);
        if(!prefs.ArabicFirst||prefs.Languages!="ara,ar,eng,en")engine?.Set("slang",prefs.SubtitleLanguage());
        foreach(var (option,value) in new[]{("sub-font",prefs.Font),("sub-color",prefs.Color),
            ("sub-border-size",prefs.Outline),("sub-back-color",prefs.Background)})
            if(value.Length>0)engine?.Set(option,value);
    }
    void SubtitlePane()
    {
        Row(L("العودة إلى المسارات","Back to tracks"),()=>Switch("tracks"));
        Label(L("يبقى تنسيق ASS الأصلي محفوظًا. تُطبّق إعدادات المظهر على الترجمة النصية البسيطة.","Native ASS styles are preserved. Styling applies to plain text subtitles."));
        var lang=Entry(L("اللغات بالترتيب","Language priority"));lang.Text=prefs.Languages;
        Row(L("اختيار مجلد إضافي","Choose subtitle folder"),()=>{
            var dialog=new OpenFolderDialog();
            if(dialog.ShowDialog()==true){prefs.SubtitleFolder=dialog.FolderName;SetSubtitlePrefs();Note(dialog.FolderName);}
        });
        if(prefs.SubtitleFolder!="")Row(L("إلغاء المجلد الإضافي","Remove extra folder"),()=>{
            prefs.SubtitleFolder="";engine?.Set("sub-file-paths","sub;subs;Subs;Subtitles;subtitles");DrawPane();
        });
        var font=Entry(L("الخط","Font"));font.Text=prefs.Font;
        var color=Entry(L("اللون","Color")+"   #FFFFFF");color.Text=prefs.Color;
        var outline=Entry(L("سُمك الحدود","Border width"));outline.Text=prefs.Outline;
        var back=Entry(L("الخلفية","Background")+"   #80000000");back.Text=prefs.Background;
        Row(L("حفظ الإعدادات","Save settings"),()=>{
            prefs.Languages=lang.Text.Trim();prefs.Font=font.Text.Trim();
            prefs.Color=color.Text.Trim();prefs.Outline=outline.Text.Trim();prefs.Background=back.Text.Trim();
            SetSubtitlePrefs();
            LocalFiles.Write(Preferences,prefs);
            Note(L("تسري أولوية اللغات على الفيديو التالي","Language priority applies to the next video"));
        },true);
    }
}
