using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using UTA.Engine.Share;
using UTA.Settings;
using Microsoft.Win32;

namespace UTA.Library;

internal sealed partial class Hub
{
    void BackupSettings()
    {
        Say(L("نسخة إعدادات UTA","UTA backup"),22,"#FFFFFF");
        Say(L("يحفظ ملفًا شخصيًا يشمل إعدادات التسجيل والاختصارات والمشغّل والفهرس وسجل المشاهدة ومسارات الملفات. لا تشاركه.","Contains private paths, recording settings, shortcuts, player configuration, catalog and viewing history. Keep private."));
        Row(OutlinedAction("export",L("تصدير ZIP","Export ZIP"),()=>{
            if(PickFolder() is {} dest){
                string path=Vault.NewName(dest,AppInfo.ProfileName.Replace(' ','-'));
                Vault.Export(db,SettingsStore.LocalDataDir,path);
                Notify(L("تم حفظ النسخة الاحتياطية","Backup exported"));
                var exported=T(path,13,mint);exported.FlowDirection=FlowDirection.LeftToRight;
                Row(exported,IconAction("folder-open",L("فتح المجلد","Open folder"),()=>Process.Start(new ProcessStartInfo("explorer.exe","/select,\""+path+"\""){UseShellExecute=true})));
            }
        }),IconAction("clock-counter-clockwise",L("استعادة بعد الإغلاق","Restore after closing"),()=>{
            if(!Confirm(L("إغلاق المشغّل لاختيار نسخة شخصية موثوقة؟","Close Player to select your trusted backup?")))return;
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,ArgumentList={"--restore-dev",Environment.ProcessId.ToString()}});
            Owner.CloseWorkspaceOnly();
        }));
    }
    internal static int RestoreDev(string[] args)
    {
        try{
            if(args.Length==2 && int.TryParse(args[1],out int id))
                try{using var prior=Process.GetProcessById(id);if(!prior.WaitForExit(10000))return 2;}catch(ArgumentException){}
            foreach(var p in Process.GetProcessesByName("UTA"))
                using(p)if(p.Id!=Environment.ProcessId && p.MainModule?.FileName is {} name && FileVersionInfo.GetVersionInfo(name).ProductVersion!=null &&
                    (name.Equals(Environment.ProcessPath,StringComparison.OrdinalIgnoreCase)||(!AppInfo.IsRelease && (name.Contains("UTA Dev",StringComparison.OrdinalIgnoreCase)||name.Contains("UTA-Dev",StringComparison.OrdinalIgnoreCase)))))throw new IOException("Close other windows using this profile.");
            if(PickFile("UTA backup|*.zip") is not {} file)return 0;
            if(MessageBox.Show("استعادة إعدادات UTA والفهرس؟ استخدم نسختك الخاصة فقط. قد تنفذ ملفات MPV أوامر على جهازك.\nRestore trusted personal backup only. MPV configuration can execute commands.\n"+file,
                AppInfo.Name,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return 0;
            Vault.Import(SettingsStore.LocalDataDir,file);
            MessageBox.Show("✓  "+AppInfo.Name);return 0;
        }catch(Exception e){MessageBox.Show(e.Message,AppInfo.Name);return 2;}
    }
}
