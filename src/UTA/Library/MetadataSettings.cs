using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace UTA.Library;

internal sealed class MetadataToken(string player)
{
    readonly string file=Path.Combine(player,"credentials","tmdb.bin");
    static readonly byte[] context=Encoding.UTF8.GetBytes(AppInfo.Name+" TMDB");
    public bool Stored=>File.Exists(file);
    public string Read()=>Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(file),context,DataProtectionScope.CurrentUser));
    public void Save(string token)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(token),context,DataProtectionScope.CurrentUser);
        string temp=file+"."+Guid.NewGuid().ToString("N");
        try{File.WriteAllBytes(temp,bytes);File.Move(temp,file,true);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public void Forget()=>File.Delete(file);
}

internal sealed partial class Hub
{
    readonly DispatcherTimer metadataPulse=new(){Interval=TimeSpan.FromMilliseconds(550)};
    readonly MetadataToken tokenStore;
    string? credentialMessage;
    TextBlock? metadataSectionState;
    string Description(FetchIssue issue)=>issue switch{
        FetchIssue.Offline=>L("الاتصال غير متاح. تحقق من الشبكة ثم حدّث العمل.","Network unavailable. Check the connection and refresh this title."),
        FetchIssue.NoMatch=>L("لم يُعثر على العمل. جرّب اسمه الأصلي أو عنوانًا بديلًا.","No title found. Try its original name or another title."),
        FetchIssue.Unclear=>L("الاسم غير واضح. عدّل العنوان ثم ابحث مجددًا.","Unclear title. Edit its name and search again."),
        FetchIssue.Unavailable=>L("المصدر غير متاح مؤقتًا. أعد المحاولة لاحقًا.","Provider temporarily unavailable. Try again later."),
        FetchIssue.TokenRequired=>L("جرّب إضافة رمز قراءة TMDB من إعدادات المعلومات.","Try adding a TMDB read token in Metadata settings."),
        FetchIssue.TokenRejected=>L("رفض المصدر الرمز. تحقق من رمز قراءة TMDB.","Provider rejected the token. Check your TMDB read token."),
        FetchIssue.Review=>L("توجد نتائج متشابهة. افتح تصحيح المطابقة لاختيار العمل.","Similar results. Open Identify / Fix Match to choose one."),
        FetchIssue.ArtworkMissing=>L("المصدر لا يوفر بوسترًا لهذا العمل. يمكنك اختيار صورة.","The provider has no poster for this title. Choose a local image."),
        FetchIssue.ArtworkUnavailable=>L("تعذر تنزيل البوستر. حدّث العمل لاحقًا أو اختر صورة.","Poster download failed. Refresh later or choose an image."),
        _=>""
    };

    void RefreshMetadata(IEnumerable<string> keys)
    {
        if(!db.Options.Online)
        {
            Notify(L("فعّل جلب المعلومات في الإعدادات أولًا.","Enable online metadata in Settings first."),true);
            return;
        }
        Metadata.Refresh(db,keys);index.Fetch();Reload();Notify(L("تمت جدولة تحديث المعلومات","Metadata refresh queued"));
    }

    void MetadataStatus()
    {
        int total=shows.Values.Count(a=>a.Any(Metadata.Eligible));
        int completed=shows.Values.Count(a=>a.Any(Metadata.Eligible)&&For(a).Data!=null);
        var active=Volatile.Read(ref Metadata.ActiveTitle);
        string count=$"{completed}/{total} "+L("اكتملت معلوماتها","with metadata");
        if(active!="")metadataState.Text=L("جارٍ جلب المعلومات","Fetching metadata")+"   ·   "+count;
        else if(!db.Options.Online)metadataState.Text=L("محلي فقط","Offline mode")+"   ·   "+count;
        else if(db.Options.Pause || db.Options.PauseWhileGaming && GameMode.Busy)metadataState.Text=L("الجلب معلّق","Fetching paused")+"   ·   "+count;
        else metadataState.Text=count;
        if(index.Indexing)metadataState.Text=(db.Options.Pause?L("الفحص متوقف","Paused"):L("جارٍ الفهرسة","Indexing"))+"  "+index.Scanned+"   ·   "+metadataState.Text;
        if(metadataSectionState!=null)metadataSectionState.Text=metadataState.Text;
    }

    async void RefreshPosters(Button button)
    {
        if(!db.Options.Online){Notify(L("فعّل جلب المعلومات أولًا","Enable online metadata first"),true);return;}
        var files=shows.Values.Select(a=>a.FirstOrDefault(Metadata.Eligible)).OfType<Asset>().ToArray();
        button.IsEnabled=false;
        try
        {
            var missing=await Task.Run(()=>{
                var saved=db.All<Work>();
                var keys=files.Where(a=>Metadata.MissingPoster(db,saved.GetValueOrDefault(a.Show)??new(),a))
                    .Select(a=>a.Show).ToArray();
                if(keys.Length>0 && db.Options.Online)Metadata.Refresh(db,keys,true);
                return keys;
            });
            if(ending||!db.Options.Online)return;
            if(missing.Length>0)index.Fetch();
            Notify(missing.Length==0?L("الأغلفة مكتملة","No missing posters"):
                L($"تمت جدولة {missing.Length} غلاف",$"{missing.Length} posters queued"));
        }
        catch(ObjectDisposedException){}
        catch(Exception ex){Notify(ex.Message,true);}
        finally{button.IsEnabled=true;}
    }

    internal void OpenSettingsGroup(int group,int subTab=0){settingsGroup=group;playerSettingsTab=subTab;Open("sources");}
    void MetadataControls()
    {
        int start=body.Children.Count;
        metadataSectionState=T("",14,mint);
        body.Children.Add(metadataSectionState);
        MetadataStatus();metadataPulse.Start();
        var options=db.Options;
        var online=new CheckBox{Content=L("جلب المعلومات والصور عبر الإنترنت","Fetch metadata and artwork online"),IsChecked=options.Online,Style=(Style)Owner.FindResource("PreferenceSwitch")};
        online.Click+=(_,_)=>{
            options=db.Options;options.Online=online.IsChecked==true;db.Put("main",options);index.Fetch();Reload();
        };
        body.Children.Add(online);
        Say(L("يرسل البحث عنوان العمل إلى Kitsu أو TVmaze أو TMDB. تحفظ البيانات والصور محليًا.","Lookup sends titles to Kitsu, TVmaze or TMDB. Results and artwork are cached on this device."));
        Button missing=null!;
        missing=OutlinedAction("image",L("جلب الأغلفة الناقصة فقط","Fetch missing posters"),()=>RefreshPosters(missing));
        Row(missing,IconAction("arrows-clockwise",L("تحديث معلومات المكتبة بالكامل","Refresh all metadata"),()=>RefreshMetadata(shows.Values.Where(a=>a.Any(Metadata.Eligible)).Select(a=>a[0].Show))));
        GroupOptions(start);start=body.Children.Count;
        Say("TMDB",18,"#FFFFFF");
        Say(L("الرمز اختياري. افتح إعدادات API في حساب TMDB، اطلب وصول API وانسخ API Read Access Token. يعمل Kitsu وTVmaze دون رمز.",
            "Optional. Open API settings in your TMDB account, request API access, then copy the API Read Access Token. Kitsu and TVmaze work without a token."));
        var token=new PasswordBox{Width=250,Padding=new(9),Margin=new(5),FlowDirection=FlowDirection.LeftToRight};
        token.ToolTip="TMDB API Read Access Token";
        var remember=new CheckBox{Content=L("حفظ مشفر في حساب Windows الحالي","Save encrypted for this Windows account"),IsChecked=tokenStore.Stored,Style=(Style)Owner.FindResource("PreferenceSwitch"),Margin=new(4,6,4,6)};
        Row(token,Btn(L("استخدام الرمز","Use token"),()=>{
            var value=token.Password.Trim();
            if(value=="")return;
            if(value.Any(char.IsWhiteSpace)){credentialMessage=L("ألصق رمز القراءة وحده","Paste the read token alone");Render();return;}
            if(remember.IsChecked==true)tokenStore.Save(value);
            else if(tokenStore.Stored)tokenStore.Forget();
            Metadata.Token=value;token.Clear();
            credentialMessage=L("تم ضبط الرمز","Token set");
            Metadata.Refresh(db,shows.Values.Where(a=>For(a).Issue is FetchIssue.TokenRequired or FetchIssue.TokenRejected).Select(a=>a[0].Show));
            index.Fetch();Reload();
        },true));
        body.Children.Add(remember);
        Row(Btn("TMDB API ↗",()=>Visit("https://www.themoviedb.org/settings/api")),Btn(L("حذف الرمز","Forget token"),()=>{
            tokenStore.Forget();Metadata.Token="";token.Clear();credentialMessage=L("تم حذف الرمز","Token removed");Render();
        }));
        Say(credentialMessage??(Metadata.Token==""?L("لا يوجد رمز","No token set"):tokenStore.Stored?L("الرمز محفوظ مشفرًا","Token saved encrypted"):L("الرمز متاح للجلسة","Token set for this session")));
        GroupOptions(start);
        Credits();
    }
}
