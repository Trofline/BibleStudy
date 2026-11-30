using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace BibleStudy.App;

/// <summary>
/// A small flag beside the name of a language (Deutsch with the German flag …). The flags are one picture (Assets/flags.png, drawn from the
/// MIT-licensed "flag-icons", 60×45 each, 16 in a row, in the order of <see cref="FlagCodes"/>), so no emoji font is needed: Windows has no flag emojis.
/// The country of a language is the one .NET names for it (de → DE, pt → BR); a language without a country gets a small globe.
/// </summary>
public partial class MainWindow
{
    static readonly string[] FlagCodes = "ad,ae,af,ag,ai,al,am,ao,aq,ar,as,at,au,aw,ax,az,ba,bb,bd,be,bf,bg,bh,bi,bj,bl,bm,bn,bo,bq,br,bs,bt,bv,bw,by,bz,ca,cc,cd,cf,cg,ch,ci,ck,cl,cm,cn,co,cp,cr,cu,cv,cw,cx,cy,cz,de,dg,dj,dk,dm,do,dz,ec,ee,eg,eh,er,es,et,eu,fi,fj,fk,fm,fo,fr,ga,gb,gd,ge,gf,gg,gh,gi,gl,gm,gn,gp,gq,gr,gs,gt,gu,gw,gy,hk,hm,hn,hr,ht,hu,ic,id,ie,il,im,in,io,iq,ir,is,it,je,jm,jo,jp,ke,kg,kh,ki,km,kn,kp,kr,kw,ky,kz,la,lb,lc,li,lk,lr,ls,lt,lu,lv,ly,ma,mc,md,me,mf,mg,mh,mk,ml,mm,mn,mo,mp,mq,mr,ms,mt,mu,mv,mw,mx,my,mz,na,nc,ne,nf,ng,ni,nl,no,np,nr,nu,nz,om,pa,pc,pe,pf,pg,ph,pk,pl,pm,pn,pr,ps,pt,pw,py,qa,re,ro,rs,ru,rw,sa,sb,sc,sd,se,sg,sh,si,sj,sk,sl,sm,sn,so,sr,ss,st,sv,sx,sy,sz,tc,td,tf,tg,th,tj,tk,tl,tm,tn,to,tr,tt,tv,tw,tz,ua,ug,um,un,us,uy,uz,va,vc,ve,vg,vi,vn,vu,wf,ws,xk,xx,ye,yt,za,zm,zw".Split(',');
    const int FlagW = 60, FlagH = 45, FlagCols = 16;
    static Bitmap? _flagSheet;
    static bool _flagSheetFailed;

    /// <summary>Where .NET picks a country that is not the one people think of, or knows no country for an old language.</summary>
    static readonly Dictionary<string, string> FlagOverrides = new(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = "gb", ["la"] = "va", ["lat"] = "va", ["heb"] = "il", ["grc"] = "gr", ["el"] = "gr", ["he"] = "il", ["hbo"] = "il", ["ar"] = "sa", ["fa"] = "ir", ["sw"] = "tz",
        ["zh"] = "cn", ["hi"] = "in", ["ko"] = "kr", ["ja"] = "jp", ["uk"] = "ua", ["cs"] = "cz", ["da"] = "dk", ["sv"] = "se", ["nb"] = "no", ["no"] = "no",
        ["et"] = "ee", ["sq"] = "al", ["hy"] = "am", ["ka"] = "ge", ["vi"] = "vn", ["ur"] = "pk", ["bn"] = "bd", ["ms"] = "my", ["tl"] = "ph", ["fil"] = "ph",
    };

    /// <summary>The two letters of the country whose flag stands for a language (given by its English name, as the list of translations has it).</summary>
    string? FlagCountry(string english)
    {
        var code = _all.FirstOrDefault(t => t.LanguageName == english)?.Language ?? "";
        if (code.Length == 0) return null;
        try
        {
            var c = System.Globalization.CultureInfo.GetCultures(System.Globalization.CultureTypes.NeutralCultures)
                .FirstOrDefault(x => x.Name != "" && (x.ThreeLetterISOLanguageName == code || x.Name == code));
            if (FlagOverrides.TryGetValue(c?.Name ?? code, out var o)) return o;
            if (c is null) return null;
            var region = new System.Globalization.RegionInfo(System.Globalization.CultureInfo.CreateSpecificCulture(c.Name).Name);
            var two = region.TwoLetterISORegionName.ToLowerInvariant();
            return two.Length == 2 && two != "zz" ? two : null;
        }
        catch (Exception ex) when (ex is ArgumentException or System.Globalization.CultureNotFoundException) { return null; }
    }

    /// <summary>The flag of a language as a little rounded picture <paramref name="width"/> wide (a globe when there is none).</summary>
    Control FlagOf(string english, double width = 20)
    {
        var height = Math.Round(width * 0.75);
        var country = FlagCountry(english);
        var i = country is null ? -1 : Array.IndexOf(FlagCodes, country);
        var sheet = i < 0 ? null : FlagSheet();
        if (sheet is null)
            return new Icon { Data = Geometry.Parse("M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20z M2 12h20 M12 2a15 15 0 0 1 0 20 M12 2a15 15 0 0 0 0 20"), IconSize = height + 1, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
        var image = new Image
        {
            Source = new CroppedBitmap(sheet, new PixelRect(i % FlagCols * FlagW, i / FlagCols * FlagH, FlagW, FlagH)),
            Width = width, Height = height, Stretch = Stretch.Fill,
        };
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
        var frame = new Border { Width = width, Height = height, CornerRadius = new(3), ClipToBounds = true, Child = image, VerticalAlignment = VerticalAlignment.Center, BorderThickness = new(0.5) };
        frame.Bind(Border.BorderBrushProperty, this.GetResourceObservable("BsBorder"));
        return frame;
    }

    static Bitmap? FlagSheet()
    {
        if (_flagSheet is not null || _flagSheetFailed) return _flagSheet;
        try
        {
            using var s = AssetLoader.Open(new Uri("avares://BibleStudy.App/Assets/flags.png"));
            _flagSheet = new Bitmap(s);
        }
        catch (Exception ex) { _flagSheetFailed = true; ErrorLog.Write(ex); }   // no flags is no reason to fail: the names stand alone
        return _flagSheet;
    }
}
