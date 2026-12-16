using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;

namespace Asher.Patching.ContentPatcher.V2
{
    /// <summary>
    /// Normalizes manifest metadata into a predictable, serializer-independent shape: strings,
    /// booleans, <see cref="long"/> / <see cref="double"/> numbers, lists and string-keyed
    /// dictionaries. The .NET Framework JavaScriptSerializer already yields primitives; the net8
    /// test shim yields System.Text.Json.JsonElement, which is reduced here by reflection so this
    /// assembly keeps no System.Text.Json dependency. Loaders never see JsonElement.
    /// </summary>
    public static class AssetMetadata
    {
        public static Dictionary<string, object> Normalize(IDictionary<string, object> source)
        {
            var result = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            if (source == null)
                return result;

            foreach (var pair in source)
            {
                if (string.IsNullOrEmpty(pair.Key))
                    continue;

                result[pair.Key] = NormalizeValue(pair.Value);
            }

            return result;
        }

        public static object NormalizeValue(object value)
        {
            if (value == null)
                return null;

            object jsonValue;
            if (TryNormalizeJsonElement(value, out jsonValue))
                return jsonValue;

            if (value is string || value is bool)
                return value;

            var typeCode = Type.GetTypeCode(value.GetType());
            switch (typeCode)
            {
                case TypeCode.Byte:
                case TypeCode.SByte:
                case TypeCode.Int16:
                case TypeCode.UInt16:
                case TypeCode.Int32:
                case TypeCode.UInt32:
                case TypeCode.Int64:
                    return Convert.ToInt64(value, CultureInfo.InvariantCulture);
                case TypeCode.UInt64:
                    try
                    {
                        return Convert.ToInt64(value, CultureInfo.InvariantCulture);
                    }
                    catch (OverflowException)
                    {
                        return Convert.ToDouble(value, CultureInfo.InvariantCulture);
                    }
                case TypeCode.Single:
                case TypeCode.Double:
                case TypeCode.Decimal:
                    return Convert.ToDouble(value, CultureInfo.InvariantCulture);
            }

            if (value is IDictionary dictionary)
            {
                var map = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                foreach (DictionaryEntry entry in dictionary)
                {
                    var key = entry.Key != null ? entry.Key.ToString() : string.Empty;
                    if (!string.IsNullOrEmpty(key))
                        map[key] = NormalizeValue(entry.Value);
                }
                return map;
            }

            if (value is IEnumerable enumerable)
            {
                var list = new List<object>();
                foreach (var item in enumerable)
                    list.Add(NormalizeValue(item));
                return list;
            }

            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        public static bool TryGetInt64(
            IReadOnlyDictionary<string, object> metadata,
            string key,
            out long value)
        {
            value = 0;
            if (metadata == null || string.IsNullOrEmpty(key))
                return false;

            object raw;
            if (!metadata.TryGetValue(key, out raw) || raw == null)
                return false;

            try
            {
                value = Convert.ToInt64(raw, CultureInfo.InvariantCulture);
                return true;
            }
            catch (Exception ex) when (
                ex is FormatException ||
                ex is InvalidCastException ||
                ex is OverflowException)
            {
                return false;
            }
        }

        private static bool TryNormalizeJsonElement(object value, out object result)
        {
            result = null;
            var type = value.GetType();
            if (!string.Equals(type.FullName, "System.Text.Json.JsonElement", StringComparison.Ordinal))
                return false;

            var kind = ReadJsonMember(value, type, "ValueKind");
            var kindName = kind != null ? kind.ToString() : string.Empty;
            switch (kindName)
            {
                case "String":
                    result = Invoke(value, type, "GetString");
                    return true;
                case "True":
                case "False":
                    result = Invoke(value, type, "GetBoolean");
                    return true;
                case "Number":
                    try
                    {
                        result = Invoke(value, type, "GetInt64");
                    }
                    catch (Exception)
                    {
                        result = Invoke(value, type, "GetDouble");
                    }
                    return true;
                case "Array":
                    result = NormalizeJsonArray(Invoke(value, type, "EnumerateArray"));
                    return true;
                case "Object":
                    result = NormalizeJsonObject(Invoke(value, type, "EnumerateObject"));
                    return true;
                default:
                    return true; // Null / Undefined
            }
        }

        private static List<object> NormalizeJsonArray(object enumerator)
        {
            var list = new List<object>();
            foreach (var item in (IEnumerable)enumerator)
                list.Add(NormalizeValue(item));
            return list;
        }

        private static Dictionary<string, object> NormalizeJsonObject(object enumerator)
        {
            var map = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in (IEnumerable)enumerator)
            {
                var propertyType = property.GetType();
                var name = ReadJsonMember(property, propertyType, "Name") as string;
                var propertyValue = ReadJsonMember(property, propertyType, "Value");
                if (!string.IsNullOrEmpty(name))
                    map[name] = NormalizeValue(propertyValue);
            }
            return map;
        }

        private static object ReadJsonMember(object instance, Type type, string name)
        {
            var property = type.GetProperty(name);
            return property != null ? property.GetValue(instance, null) : null;
        }

        private static object Invoke(object instance, Type type, string name)
        {
            var method = type.GetMethod(name, Type.EmptyTypes);
            if (method == null)
                throw new MissingMethodException(type.FullName, name);

            return method.Invoke(instance, null);
        }
    }
}
