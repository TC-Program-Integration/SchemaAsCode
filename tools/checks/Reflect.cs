using System;
using System.Reflection;

namespace SchemaChecks
{
    /// <summary>
    /// Sets the read-only properties of SDK metadata (MetadataId, IsManaged, Attributes, Keys…)
    /// through their internal setters, as Dataverse does when it returns metadata
    /// </summary>
    internal static class Reflect
    {
        public static T Set<T>(T target, string property, object value)
        {
            for (var type = target.GetType(); type != null; type = type.BaseType)
            {
                var info = type.GetProperty(property, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (info == null) continue;
                var setter = info.GetSetMethod(true);
                if (setter == null) throw new InvalidOperationException($"{type.Name}.{property} has no setter.");
                setter.Invoke(target, new[] { value });
                return target;
            }

            throw new InvalidOperationException($"{target.GetType().Name} has no property {property}.");
        }
    }
}
