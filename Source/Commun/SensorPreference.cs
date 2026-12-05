using System;
using System.Collections.Generic;

internal static class SensorPreference
{
    internal static T Find<T>(IEnumerable<T> readings,Func<T,string> getId,string saved) where T:class
    {
        if(string.IsNullOrEmpty(saved))return null;
        string identity=WithoutSlot(saved);
        T match=null;
        bool ambiguous=false;
        foreach(T reading in readings)
        {
            string id=getId(reading);
            if(string.Equals(id,saved,StringComparison.Ordinal))return reading;
            if(identity==null||!string.Equals(WithoutSlot(id),identity,StringComparison.Ordinal))continue;
            if(match==null)match=reading;
            else ambiguous=true;
        }
        return ambiguous?null:match;
    }

    private static string WithoutSlot(string id)
    {
        if(string.IsNullOrEmpty(id)||(!id.StartsWith("HW:",StringComparison.Ordinal)&&
            !id.StartsWith("HWiNFO:",StringComparison.Ordinal)))
            return null;
        int sourceEnd=id.IndexOf(':');
        int slotEnd=id.IndexOf(':',sourceEnd+1);
        return slotEnd<0?null:id.Substring(0,sourceEnd+1)+id.Substring(slotEnd+1);
    }
}
