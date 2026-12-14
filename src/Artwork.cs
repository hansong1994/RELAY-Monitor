using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Windows.Media.Imaging;

namespace Relay
{
    // An immutable snapshot is shared by the three artwork surfaces. The last
    // verified snapshot is available independently of the network on startup.
    internal sealed partial class Artwork
    {
        internal const string Original="https://web.hycdn.cn/endfield/official-v4/_next/static/media/kv_v1d7.0ccab92e.jpg";
        const int Limit=24*1024*1024;
        const int Magic=0x31564B52;
        internal readonly BitmapImage Image;
        internal readonly string Url, Hash;
        internal readonly Version Edition;
        internal readonly bool Recovered;
        internal string Name { get {return IsLocal?Title:Edition==null?"官网主视觉":"官网主视觉  v"+Edition;} }
        internal static string Folder { get {return Path.Combine(Prefs.Folder,"Artwork");} }
        internal static string Current { get {return Path.Combine(Folder,"current.kv");} }
        internal static string Previous { get {return Path.Combine(Folder,"previous.kv");} }

        private Artwork(string url,string hash,BitmapImage image,bool recovered=false,int builtIn=-1,string source=null,string localName=null){
            Url=url;Hash=hash;Image=image;Recovered=recovered;
            LocalName=localName;
            Edition=IsLocal?null:builtIn>=0?new Version(1,builtIn):VersionOf(url);
            Included=builtIn;SourceFile=source;
        }
        internal static Version VersionOf(string url){
            var found=Regex.Match(new Uri(url).AbsolutePath,@"(?i)/kv[_-]?v?(\d{1,3})[d._-](\d{1,3})(?=[._-])");
            return found.Success?new Version(int.Parse(found.Groups[1].Value),int.Parse(found.Groups[2].Value)):null;
        }
        static string Digest(byte[] b){
            using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(b)).Replace("-","");
        }
        static BitmapImage Decode(byte[] data,int width=2100){
            if(data==null||data.Length<1024||data.Length>Limit)throw new InvalidDataException("图片大小异常");
            int n=data.Length;
            bool jpg=data[0]==255&&data[1]==216&&data[2]==255;
            bool png=data[0]==137&&data[1]==80&&data[2]==78&&data[3]==71;
            bool webp=Encoding.ASCII.GetString(data,0,4)=="RIFF"&&Encoding.ASCII.GetString(data,8,4)=="WEBP";
            if(!(jpg||png||webp))throw new InvalidDataException("不支持的图片格式");
            if((jpg&&(data[n-2]!=255||data[n-1]!=217))||(png&&Encoding.ASCII.GetString(data,n-8,4)!="IEND")||
                (webp&&(long)BitConverter.ToUInt32(data,4)+8!=n))
                throw new InvalidDataException("图片下载不完整");
            using(var stream=new MemoryStream(data,false)){
                var header=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat|BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
                var frame=header.Frames[0];int w=frame.PixelWidth,h=frame.PixelHeight;
                if(w<960||h<480||w<=h||w>12288||h>8192||w*(long)h>48000000)
                    throw new InvalidDataException("没有找到高清横版插画");
                var img=new BitmapImage();
                using(var source=new MemoryStream(data,false)){
                    img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;
                    // StreamSource has no URI cache key. A newly opened stream always reads the supplied bytes.
                    img.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
                    img.DecodePixelWidth=Math.Min(width,w);
                    img.StreamSource=source;img.EndInit();img.Freeze();
                }
                return img;
            }
        }
        internal static Artwork Load(bool builtInOnly=false){
            bool recover=false;
            if(!builtInOnly){
                if(File.Exists(Current)){
                    try{return FromFile(Current,2100,false);}catch(Exception){recover=true;}
                }
                foreach(var entry in Saved()){
                    try{return FromFile(entry.SourceFile,2100,true);}catch(Exception){recover=true;}
                }
            }
            return Embedded(7,2100,recover);
        }

        // A single file contains the source address, hash and image so a crash
        // cannot leave a new URL pointing to the previous artwork.
        internal static Artwork Install(Artwork old,string url,byte[] data){
            if(!ArtworkSource.IsArtwork(url)||url.Length>2048)throw new InvalidDataException("插画来源不符");
            var next=VersionOf(url);
            if(next!=null&&old.Edition!=null&&next<old.Edition)
                throw new InvalidDataException("官网暂时返回旧版插画");
            if(data==null||data.Length>Limit)throw new InvalidDataException("图片大小异常");
            var digest=Digest(data);
            if(old.Hash==digest&&old.Url==url&&!old.Recovered)return old;
            var result=new Artwork(url,digest,Decode(data),false,-1,Current);
            Directory.CreateDirectory(Folder);
            string temp=Path.Combine(Folder,Guid.NewGuid().ToString("N")+".tmp");
            try{
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var writer=new BinaryWriter(stream,Encoding.UTF8)){
                    writer.Write(Magic);writer.Write(url);writer.Write(digest);writer.Write(data);
                    writer.Flush();stream.Flush(true);
                }
                if(File.Exists(Current)){
                    if(!old.Recovered&&old.Hash!=digest)PreserveCurrent(old);
                    File.Replace(temp,Current,null);
                }
                else File.Move(temp,Current);
                return result;
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        internal Artwork Check(bool manual){
            var url=ArtworkSource.Discover(manual);
            // Content-addressed media don't need a second download on each check.
            if(!manual&&!Recovered&&Url==url&&Regex.IsMatch(url,@"(?i)\.[a-f0-9]{7,64}\.(jpe?g|webp|png)(?:$|\?)"))return this;
            return Install(this,url,ArtworkSource.Download(url,manual));
        }
    }
}
