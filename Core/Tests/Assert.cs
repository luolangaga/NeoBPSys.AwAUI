namespace Xunit;
// Lightweight static harness, only for invoking the original pure model tests without reflection.
[AttributeUsage(AttributeTargets.Method)] public sealed class FactAttribute:Attribute{}
[AttributeUsage(AttributeTargets.Method)] public sealed class TheoryAttribute:Attribute{}
[AttributeUsage(AttributeTargets.Method)] public sealed class MemberDataAttribute(string name):Attribute { public string MemberName {get;}=name; }
public static class Assert
{
    public static void True(bool value) { if(!value) throw new Exception("Expected true."); }
    public static void False(bool value) => True(!value);
    public static void Null(object? value) { if(value is not null) throw new Exception("Expected null.");}
    public static void NotNull(object? value) { if(value is null) throw new Exception("Expected non-null.");}
    public static void NotSame(object? expected,object? actual){ if(ReferenceEquals(expected,actual)) throw new Exception("Expected different reference.");}
    public static void Equal<T>(T expected,T actual)
    {
        if(expected is System.Collections.IEnumerable a && actual is System.Collections.IEnumerable b && expected is not string && actual is not string)
        {
            if(!a.Cast<object?>().SequenceEqual(b.Cast<object?>())) throw new Exception("Sequences differ.");
            return;
        }
        if(!EqualityComparer<T>.Default.Equals(expected,actual)) throw new Exception($"Expected {expected}, got {actual}.");
    }
    public static void Equal<T>(IEnumerable<T> expected,IEnumerable<T> actual)
    { if(!expected.SequenceEqual(actual)) throw new Exception("Sequences differ."); }
    public static void All<T>(IEnumerable<T> values,Action<T> assert){ foreach(var x in values) assert(x); }
}
