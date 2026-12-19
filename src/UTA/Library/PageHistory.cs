namespace UTA.Library;

internal sealed partial class Hub
{
    internal record Page(string Tab,string Detail,int? Season,int Group,string Root,string Genre,
        string Resolution,string Year,string State,string Order,string Query,int Limit,int ListLimit,
        double Offset,double Previous);
    internal Page Snapshot()=>new(page,detail,selected,settingsGroup,rootFilter,genre,resolution,year,state,
        order,search.Text,limit,listLimit,scroll.VerticalOffset,previous);
    internal bool Replay(string path)
    {
        var item=assets.FirstOrDefault(f=>string.Equals(f.Path,path,StringComparison.OrdinalIgnoreCase));
        if(item==null||!shows.TryGetValue(item.Show,out var title))return false;
        Play(title,item,true);return true;
    }
    internal void Restore(Page p)
    {
        page=p.Tab;detail=p.Detail;selected=p.Season;settingsGroup=p.Group;rootFilter=p.Root;
        genre=p.Genre;resolution=p.Resolution;year=p.Year;state=p.State;order=p.Order;
        search.Text=p.Query;filter.Stop();limit=p.Limit;listLimit=p.ListLimit;previous=p.Previous;
        location=p.Offset;
        if(!IsVisible)Open();
        else {if(dirty)Reload();else Render();RestoreScroll(location);}
    }
}
