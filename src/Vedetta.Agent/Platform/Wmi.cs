using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;

namespace Vedetta.Agent.Platform;

/// <summary>Interrogazioni WMI/CIM con timeout; i risultati sono copiati in dizionari per non tenere aperti oggetti COM.</summary>
internal static class Wmi
{
    public const string Cimv2 = @"root\cimv2";
    public const string Storage = @"root\Microsoft\Windows\Storage";
    public const string Wmi32 = @"root\wmi";

    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(60);

    public static List<WmiRecord> Query(string scope, string wql, TimeSpan? timeout = null)
    {
        var result = new List<WmiRecord>();
        var options = new EnumerationOptions
        {
            Timeout = timeout ?? DefaultTimeout,
            ReturnImmediately = true,
            Rewindable = false,
        };

        using (var searcher = new ManagementObjectSearcher(new ManagementScope(scope), new ObjectQuery(wql), options))
        using (var collection = searcher.Get())
        {
            foreach (ManagementBaseObject item in collection)
            {
                using (item)
                {
                    result.Add(WmiRecord.From(item));
                }
            }
        }

        return result;
    }

    public static WmiRecord? First(string scope, string wql) => Query(scope, wql).FirstOrDefault();
}

internal sealed class WmiRecord
{
    private readonly Dictionary<string, object?> _values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Percorso dell'oggetto (__PATH), usato per le query ASSOCIATORS OF.</summary>
    public string? Path { get; private set; }

    public static WmiRecord From(ManagementBaseObject item)
    {
        var record = new WmiRecord();
        foreach (PropertyData property in item.Properties)
        {
            record._values[property.Name] = property.Value;
        }

        foreach (PropertyData property in item.SystemProperties)
        {
            if (property.Name == "__PATH")
            {
                record.Path = property.Value as string;
            }
        }

        return record;
    }

    public object? this[string name] => _values.TryGetValue(name, out var value) ? value : null;

    public string? GetString(string name)
    {
        var value = this[name];
        var text = value == null ? null : Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    public long? GetInt64(string name)
    {
        var value = this[name];
        if (value == null)
        {
            return null;
        }

        try
        {
            if (value is ulong unsigned)
            {
                return unsigned > long.MaxValue ? long.MaxValue : (long)unsigned;
            }

            return Convert.ToInt64(value, CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is FormatException || ex is InvalidCastException || ex is OverflowException)
        {
            return null;
        }
    }

    public int? GetInt32(string name)
    {
        var value = GetInt64(name);
        return value.HasValue && value.Value >= int.MinValue && value.Value <= int.MaxValue ? (int)value.Value : (int?)null;
    }

    public bool? GetBool(string name)
    {
        var value = this[name];
        if (value is bool flag)
        {
            return flag;
        }

        return value == null ? (bool?)null : Convert.ToInt64(value, CultureInfo.InvariantCulture) != 0;
    }

    public int[]? GetInt32Array(string name)
    {
        if (!(this[name] is Array array))
        {
            return null;
        }

        var result = new List<int>();
        foreach (var item in array)
        {
            if (item != null)
            {
                result.Add(Convert.ToInt32(item, CultureInfo.InvariantCulture));
            }
        }

        return result.ToArray();
    }

    public string[] GetStringArray(string name)
    {
        if (!(this[name] is Array array))
        {
            return new string[0];
        }

        var result = new List<string>();
        foreach (var item in array)
        {
            var text = item as string;
            if (!string.IsNullOrEmpty(text))
            {
                result.Add(text!);
            }
        }

        return result.ToArray();
    }

    /// <summary>Data in formato CIM_DATETIME (yyyymmddHHMMSS.mmmmmmsUUU) convertita in UTC.</summary>
    public DateTime? GetDateTimeUtc(string name)
    {
        var text = GetString(name);
        if (text == null)
        {
            return null;
        }

        try
        {
            return ManagementDateTimeConverter.ToDateTime(text).ToUniversalTime();
        }
        catch (Exception ex) when (ex is ArgumentException || ex is FormatException || ex is ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
