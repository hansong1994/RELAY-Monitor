using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Relay
{
    internal sealed partial class Artwork
    {
        static readonly string[] Titles={"零号委托","新潮起，故渊离","春晓时","寻遗散记","向渊行","雪凇幽梦","丹青渡","穿越甚大蘑境与你相逢"};
        static readonly string[] IncludedUrls={
            "https://web.hycdn.cn/upload/image/20260119/2c1af6fc1d669778e84a1c7dc671b544.png",
            "https://web.hycdn.cn/upload/image/20260311/29699c382486bae47a07b16becc2f1d2.jpg",
            "https://web.hycdn.cn/upload/image/20260416/a7188b0d653d36259be04d2db847f3df.jpg",
            "https://web.hycdn.cn/upload/image/20260604/9f1785bb7ba51ed472e0f6ae58650f53.jpg",
            "https://web.hycdn.cn/upload/image/20260715/a816d526872e655f6324a2f026e6be2f.jpg",
            "https://web.hycdn.cn/upload/image/20260901/08f343f9381e539b259d5be5adfbd22d.jpg",
            "https://web.hycdn.cn/upload/image/20261014/36c2e3fbd1f70b9a3402167ac404ea96.jpg",
            Original
        };
        static readonly string[] IncludedHashes={
            "E51119B9493AE470FF0AFA5723121BFBB8806ABB98C885BEB88F0EFE91EFD7C8",
            "C1CA5BF8227002C17C8334B29DA9128E59B1452FC25018876FE879EFCA3E2F49",
            "B1B9A40D9BE65FDB4F754BDBDDE073773131C8E7AC23440A9670C9FEEB136BB9",
            "2C8DEAEBEF9F4E7F99C589CD4F97BF92B3FF980B951EEBDD870D377023A6215E",
            "2EEEF3A4F80503291A79B65E050290B193B9B16FA6DC6703A96DC82442EC4B55",
            "1AFB7CD50D842B870C1832A3CBD90B20EB7B8D6AB06A6A49B25CEB15115760B6",
            "5B1E7854185787447AB338BA2A5E4434EF0078F1E247A8343DD866878B4785EA",
            "BA373CBAA7E7DF510C10C6F9DFBB21D7B39E6B89215B12406C86044F171FB2E6"
        };
        internal readonly int Included;
        internal readonly string SourceFile;
        internal string Title {
            get{
                if(IsLocal)return LocalName;
                if(Included>=0)return Titles[Included];
                return Edition!=null?"官网主视觉  v"+Edition:"官网主视觉  ·  "+Hash.Substring(0,6);
            }
        }
        internal string Tag {get{return IsLocal?"本地":Edition!=null?"V "+Edition:"KV "+Hash.Substring(0,5);}}
        internal bool IsPoster {get{return Included>=0 && Included<7;}}
        internal static string HistoryFolder {get{return Path.Combine(Folder,"History");}}

        static Artwork Embedded(int index,int width,bool recovered=false){
            string name=index==7?"Endfield.jpg":"Gallery.v1."+index+(index==0?".png":".jpg");
            BitmapImage image=null;
            if(width>0){
                using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                using(var copy=new MemoryStream()){
                    if(stream==null)throw new InvalidDataException("找不到内置插画");
                    stream.CopyTo(copy);var data=copy.ToArray();
                    if(Digest(data)!=IncludedHashes[index])throw new InvalidDataException("内置插画校验失败");
                    image=Decode(data,width);
                }
            }
            return new Artwork(IncludedUrls[index],IncludedHashes[index],image,recovered,index);
        }
        // width=0 only reads the small catalog header. Verify bytes before any decode.
        static Artwork FromFile(string file,int width,bool recover){
            using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
            using(var reader=new BinaryReader(stream,Encoding.UTF8)){
                if(stream.Length>Limit+4096||reader.ReadInt32()!=Magic)throw new InvalidDataException();
                string url=reader.ReadString(),hash=reader.ReadString();
                if(url.Length>2048||!ArtworkSource.IsArtwork(url)||hash.Length!=64||
                   hash.Any(c=>!Uri.IsHexDigit(c)))throw new InvalidDataException();
                BitmapImage image=null;
                if(width>0){
                    var bytes=reader.ReadBytes((int)(stream.Length-stream.Position));
                    if(Digest(bytes)!=hash)throw new InvalidDataException("历史插画文件损坏");
                    image=Decode(bytes,width);
                }
                return new Artwork(url,hash,image,recover,-1,file);
            }
        }
        static List<Artwork> Saved(){
            var files=new List<string>();
            try{if(Directory.Exists(HistoryFolder))files.AddRange(Directory.GetFiles(HistoryFolder,"*.kv"));}
            catch(IOException){}catch(UnauthorizedAccessException){}
            if(File.Exists(Previous))files.Add(Previous); // Read v2.2's backup in place.
            var entries=new List<Artwork>();
            foreach(var file in files){
                try{entries.Add(FromFile(file,0,false));}catch(Exception){}
            }
            return entries.OrderByDescending(a=>a.Edition).ThenByDescending(a=>a.SavedUtc).ToList();
        }
        internal DateTime SavedUtc{
            get{try{return SourceFile==null?DateTime.MinValue:File.GetLastWriteTimeUtc(SourceFile);}catch{return DateTime.MinValue;}}
        }
        static void PreserveCurrent(Artwork old){
            // current.kv must remain intact unless we have a verified historical copy.
            // Only constructed SHA-256 names are used for archive destinations.
            var actual=FromFile(Current,0,false);
            if(old.Hash!=actual.Hash)throw new IOException("插画已变化，请重新检查");
            Directory.CreateDirectory(HistoryFolder);
            var file=Path.Combine(HistoryFolder,actual.Hash+".kv");
            if(File.Exists(file)){
                try{if(FromFile(file,280,false).Hash==old.Hash)return;}catch(Exception){}
            }
            string tmp=Path.Combine(HistoryFolder,Guid.NewGuid().ToString("N")+".tmp");
            try{
                File.Copy(Current,tmp);
                if(FromFile(tmp,280,false).Hash!=old.Hash)throw new IOException("插画存档校验失败");
                if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        internal static List<Artwork> Catalog(Artwork newest){
            var list=new List<Artwork>{newest};
            list.AddRange(Saved());
            for(int i=7;i>=0;i--)list.Add(Embedded(i,0));
            return list.GroupBy(a=>a.Hash).Select(g=>g.First()).OrderByDescending(a=>a.Hash==newest.Hash)
                .ThenByDescending(a=>a.Edition).ThenByDescending(a=>a.SavedUtc).ToList();
        }
        internal Artwork Open(int width=2100){
            if(Image!=null)return this;
            if(IsLocal)return ReadLocal(SourceFile,width==2100?3200:width);
            if(Included>=0)return Embedded(Included,width);
            var decoded=FromFile(SourceFile,width,false);
            if(decoded.Hash!=Hash)throw new InvalidDataException("插画已被更新，请重新选择");
            return decoded;
        }
        internal static Artwork Select(string hash,Artwork latest){
            if(string.IsNullOrEmpty(hash)||hash==latest.Hash)return latest;
            if(hash.StartsWith("local:",StringComparison.Ordinal))return SelectLocal(hash);
            int index=Array.IndexOf(IncludedHashes,hash);
            if(index>=0)return Embedded(index,2100);
            foreach(var saved in Saved())if(saved.Hash==hash){
                try{return saved.Open();}catch(Exception){}
            }
            return null;
        }

        // Heights and centers are relative to the original poster. The release
        // notices carry text near their lower edge. Keep it outside narrow banners.
        static readonly Rect[] Crops={
            new Rect(.055,.012,.83,.315),new Rect(.14,.006,.83,.54),
            new Rect(.025,.002,.87,.498),new Rect(.095,.006,.88,.56),
            new Rect(.032,.055,.53,.585),new Rect(.085,.045,.83,.545),
            new Rect(.045,.012,.865,.594)
        };
        internal ImageBrush Cover(bool mini=false,bool card=false){
            Rect area=IsLocal?new Rect(0,0,1,1):IsPoster?Crops[Included]:card?new Rect(.02,.075,.96,.64):
                mini?new Rect(.04,.182,.86,.40):new Rect(.005,.219,.91,.343);
            if(IsPoster&&!card&&!mini){
                double[] center={.111,.213,.126,.453,.394,.297,.356};
                if(Included==4)area=new Rect(.01,.075,.56,.5);
                area=new Rect(area.X,center[Included]-.105,area.Width,.21);
            }
            return new ImageBrush(Image){Stretch=Stretch.UniformToFill,AlignmentX=AlignmentX.Center,AlignmentY=AlignmentY.Center,
                ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,Viewbox=area};
        }
    }
}
