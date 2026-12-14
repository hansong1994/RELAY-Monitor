using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;

namespace Relay
{
    internal sealed partial class Artwork
    {
        internal readonly string LocalName;
        internal bool IsLocal { get { return LocalName!=null; } }
        internal string Id { get { return IsLocal?"local:"+Hash:Hash; } }
        internal static string LocalFolder { get { return Path.Combine(Folder,"Local"); } }
        const int LocalMagic=0x31494C52; // RLI1
        static readonly UTF8Encoding LocalUtf8=new UTF8Encoding(false,true);
        static readonly object LocalWriteLock=new object();

        static bool LocalHash(string value){
            return value!=null && value.Length==64 && value.All(Uri.IsHexDigit);
        }
        static string LocalPath(string hash){
            if(!LocalHash(hash))throw new InvalidDataException("本地图片编号无效");
            return Path.Combine(LocalFolder,hash.ToUpperInvariant()+".rli");
        }
        static bool ValidLocalName(string name){
            return !string.IsNullOrWhiteSpace(name) && name.Length<=255 && name!="." && name!=".." &&
                name.IndexOfAny(Path.GetInvalidFileNameChars())<0;
        }
        // Never accept a path from the catalog label or a saved preference.
        // Do not follow junctions or symbolic links in the app-owned folders.
        static void CheckLocalFolder(bool create){
            foreach(var dir in new[]{Prefs.Folder,Folder,LocalFolder}){
                if(create && !Directory.Exists(dir))Directory.CreateDirectory(dir);
                var attributes=File.GetAttributes(dir);
                if((attributes&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=FileAttributes.Directory)
                    throw new IOException("本地图库目录不可用");
            }
        }
        static void CheckLocalFile(string file){
            var hash=Path.GetFileNameWithoutExtension(file);
            if(!string.Equals(file,LocalPath(hash),StringComparison.OrdinalIgnoreCase) ||
               (File.GetAttributes(file)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)
                throw new InvalidDataException("本地图库路径无效");
        }

        // The bounded header keeps gallery enumeration independent of image size.
        // Layout: magic, UTC ticks, UTF-8 name byte count, payload byte count,
        // 64 ASCII hex digits, UTF-8 display name, then the unmodified image.
        static Artwork ReadLocalRecord(string file,int width,BitmapImage imported,out long ticks){
            CheckLocalFile(file);
            using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
            using(var reader=new BinaryReader(stream,LocalUtf8)){
                if(reader.ReadInt32()!=LocalMagic)throw new InvalidDataException("本地图片格式无效");
                ticks=reader.ReadInt64();
                int nameLength=reader.ReadUInt16(),size=reader.ReadInt32();
                if(ticks<=0 || ticks>DateTime.MaxValue.Ticks || nameLength<1 || nameLength>1024 ||
                   size<=0 || size>LocalImage.MaxBytes || stream.Length-stream.Position!=64L+nameLength+size)
                    throw new InvalidDataException("本地图片记录损坏");
                string hash=Encoding.ASCII.GetString(reader.ReadBytes(64));
                if(!LocalHash(hash) || !string.Equals(file,LocalPath(hash),StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("本地图片编号不匹配");
                string name=LocalUtf8.GetString(reader.ReadBytes(nameLength));
                if(!ValidLocalName(name))throw new InvalidDataException("本地图片名称无效");
                BitmapImage image=null;
                if(imported!=null){
                    // A duplicate import already supplied a fully decoded image.
                    // Check the stored bytes without allocating another full copy.
                    using(var sha=SHA256.Create()){
                        if(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")!=hash)
                            throw new InvalidDataException("本地图片校验失败");
                    }
                    image=imported;
                }else if(width>0){
                    var bytes=reader.ReadBytes(size);
                    if(bytes.Length!=size || Digest(bytes)!=hash)throw new InvalidDataException("本地图片校验失败");
                    image=LocalImage.Decode(bytes,width);
                }
                return new Artwork(null,hash,image,false,-1,file,name);
            }
        }
        static Artwork ReadLocal(string file,int width){
            CheckLocalFolder(false);
            long ticks;
            return ReadLocalRecord(file,width,null,out ticks);
        }
        internal static List<Artwork> LocalEntries(){
            var records=new List<KeyValuePair<long,Artwork>>();
            try{
                CheckLocalFolder(false);
                foreach(string file in Directory.EnumerateFiles(LocalFolder,"*.rli",SearchOption.TopDirectoryOnly)){
                    try{
                        long ticks;
                        var item=ReadLocalRecord(file,0,null,out ticks);
                        records.Add(new KeyValuePair<long,Artwork>(ticks,item));
                    }catch(Exception){ /* Ignore a broken or concurrently removed entry. */ }
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
            return records.OrderByDescending(r=>r.Key).ThenBy(r=>r.Value.Hash,StringComparer.Ordinal)
                          .Select(r=>r.Value).ToList();
        }
        internal static Artwork SelectLocal(string id){
            if(id==null || id.Length!=70 || !id.StartsWith("local:",StringComparison.Ordinal))return null;
            string hash=id.Substring(6);
            if(!LocalHash(hash))return null;
            try{return ReadLocal(LocalPath(hash),3200);}
            catch(Exception){return null;}
        }
        internal static Artwork ImportLocal(string path){
            string name=Path.GetFileNameWithoutExtension(path);
            if(!ValidLocalName(name))name="本地图片";
            byte[] bytes;
            using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var reader=new BinaryReader(input)){
                long length=input.Length;
                if(length<=0 || length>LocalImage.MaxBytes)
                    throw new InvalidDataException("请选择不超过 "+(LocalImage.MaxBytes/1048576)+" MiB 的非空图片");
                bytes=reader.ReadBytes((int)length);
                if(bytes.Length!=length)throw new InvalidDataException("未能完整读取图片");
            }
            var image=LocalImage.Decode(bytes,3200);
            string hash=Digest(bytes),file=LocalPath(hash);
            if(string.Equals(Path.GetFullPath(path),Path.GetFullPath(file),StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("无法将原图作为图库副本覆盖");
            lock(LocalWriteLock){
                CheckLocalFolder(true);
                bool replace=File.Exists(file);
                if(replace){
                    CheckLocalFile(file);
                    long ticks;
                    try{return ReadLocalRecord(file,0,image,out ticks);}
                    catch(InvalidDataException){}
                    catch(EndOfStreamException){}
                    catch(DecoderFallbackException){}
                    // Reimporting the same original repairs a damaged record.
                }
                string temp=Path.Combine(LocalFolder,Guid.NewGuid().ToString("N")+".tmp");
                bool created=false;
                try{
                    using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    using(var writer=new BinaryWriter(stream,LocalUtf8)){
                        created=true;
                        var title=LocalUtf8.GetBytes(name);
                        writer.Write(LocalMagic);writer.Write(DateTime.UtcNow.Ticks);
                        writer.Write((ushort)title.Length);writer.Write(bytes.Length);
                        writer.Write(Encoding.ASCII.GetBytes(hash));writer.Write(title);writer.Write(bytes);
                        writer.Flush();stream.Flush(true);
                    }
                    if(replace)File.Replace(temp,file,null);else File.Move(temp,file);
                    created=false;
                }finally{if(created && File.Exists(temp))File.Delete(temp);}
                return new Artwork(null,hash,image,false,-1,file,name);
            }
        }
        internal void RemoveLocal(){
            if(!IsLocal || !LocalHash(Hash))return;
            string file=LocalPath(Hash);
            if(!string.Equals(SourceFile,file,StringComparison.OrdinalIgnoreCase))return;
            lock(LocalWriteLock){
                if(!File.Exists(file))return;
                // Validate the record before deleting the exact content-addressed
                // copy. The original source path is never retained.
                if(ReadLocal(file,0).Hash==Hash)File.Delete(file);
            }
        }
    }
}
