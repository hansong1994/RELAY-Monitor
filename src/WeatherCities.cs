using System;
using System.IO;
using System.Text;

namespace Relay
{
    // Binary, latitude-sorted GeoNames sample points. Read only the needed
    // band of the embedded stream. Device locations never enter this index.
    internal static class WeatherCities
    {
        const int RecordBytes=8, HeaderBytes=8;
        const double Radians=Math.PI/180;
        const double MaximumKm=80;
        const double EarthKm=6371.0;

        internal static string Nearest(double latitude,double longitude)
        {
            if(!(Math.Abs(latitude)<=90 && Math.Abs(longitude)<=180))return "";
            try
            {
                using(var stream=typeof(WeatherCities).Assembly.GetManifestResourceStream("GeoNames.cities.bin"))
                {
                    if(stream==null || !stream.CanSeek)return "";
                    using(var reader=new BinaryReader(stream))
                    {
                        if(reader.ReadUInt32()!=0x31594C52)return "";
                        int count=reader.ReadInt32();
                        if(count<=0 || count>(stream.Length-HeaderBytes)/RecordBytes)return "";
                        double radius=MaximumKm/EarthKm;
                        double degrees=radius/Radians;
                        int start=(int)Math.Floor((latitude-degrees)*100);
                        int end=(int)Math.Ceiling((latitude+degrees)*100);
                        int lo=0,hi=count;
                        while(lo<hi)
                        {
                            int mid=lo+(hi-lo)/2;
                            stream.Position=HeaderBytes+RecordBytes*mid;
                            if(reader.ReadInt16()<start)lo=mid+1;
                            else hi=mid;
                        }
                        double cos=Math.Cos(latitude*Radians);
                        double best=Math.Pow(Math.Sin(radius/2),2);
                        int address=-1;
                        stream.Position=HeaderBytes+RecordBytes*lo;
                        for(int i=lo;i<count;i++)
                        {
                            short lat=reader.ReadInt16();
                            if(lat>end)break;
                            short lon=reader.ReadInt16();
                            int offset=reader.ReadInt32();
                            double dx=Math.Sin((longitude-lon*.01)*Radians/2);
                            double dy=Math.Sin((latitude-lat*.01)*Radians/2);
                            double distance=dy*dy+cos*Math.Cos(lat*.01*Radians)*dx*dx;
                            if(distance<best){best=distance;address=offset;}
                        }
                        if(address<HeaderBytes+count*RecordBytes || address>=stream.Length)return "";
                        stream.Position=address;
                        int size=reader.ReadByte();
                        return Encoding.UTF8.GetString(reader.ReadBytes(size));
                    }
                }
            }
            catch(IOException){return "";}
            catch(NotSupportedException){return "";}
        }
    }
}
