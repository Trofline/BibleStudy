using System.Reflection;
using BibleStudy.Core;

namespace BibleStudy.Tests;

public class MonoTypesTests
{
    /// <summary>Mono (Android, iPhone) cannot load a struct that has a static field of its own nullable type; .NET on the PC can, so nobody notices there.</summary>
    [Fact]
    public void NoStructKeepsItsOwnNullable()
    {
        const BindingFlags All = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var bad = typeof(Season).Assembly.GetTypes().Where(t => t is { IsValueType: true, IsEnum: false, ContainsGenericParameters: false })
            .Where(t => t.GetFields(All).Any(f => Nullable.GetUnderlyingType(f.FieldType) == t)).Select(t => t.FullName);
        Assert.Empty(bad);
    }
}
