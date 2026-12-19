using UTA.App;

namespace UTA.Tests;

public static class AppIconTests
{
    [Test]
    public static void Windows_can_read_each_embedded_icon_size()
    {
        byte[] ico=AppIconArt.Ico();
        Assert.Equal((0,1,7),(BitConverter.ToUInt16(ico,0),BitConverter.ToUInt16(ico,2),BitConverter.ToUInt16(ico,4)));
        var encodedSizes=Enumerable.Range(0,7).Select(i=>ico[6+i*16]==0?256:ico[6+i*16]).ToArray();
        Assert.True(AppIconArt.Sizes.Order().SequenceEqual(encodedSizes.Order()),"all Windows icon directory sizes");
        using var icon=new System.Drawing.Icon(new MemoryStream(ico),32,32);
        Assert.Equal(32,icon.Width);
        var frame=System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(ico),System.Windows.Media.Imaging.BitmapCreateOptions.None,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
        Assert.True(frame.PixelWidth>=16,"Windows decodes the icon payload");
    }

    [Test]
    public static void Uta_mark_preserves_its_colors_across_themes()
    {
        using var normal=AppIconArt.Draw(64,0x65F3B9);
        using var alternate=AppIconArt.Draw(64,0xF48BA4);
        int mint=0,teal=0;
        for(int y=0;y<64;y++)
            for(int x=0;x<64;x++)
            {
                var color=normal.GetPixel(x,y);
                Assert.Equal(color,alternate.GetPixel(x,y));
                if(color.A<220)continue;
                if(color.G>190 && color.G>color.R+30 && color.B>120)mint++;
                if(color.G is >100 and <205 && color.G>color.R+20 && color.B>65)teal++;
            }
        Assert.True(mint>30&&teal>30,"both brand colors are present");
    }
}
