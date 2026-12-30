using System;
using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using HarmonyLib;

namespace NOInfantry.Squads
{
    // Runtime-type/member-name keys preserve AccessTools' inheritance/hiding
    // rules. Closed generic caches avoid boxing exact primitive/struct fields.
    // Reflection fallback preserves readonly, mismatched and dynamic-object use.
    internal static class F
    {
        private readonly struct Key:IEquatable<Key>
        {
            internal readonly Type Type;internal readonly string Name;
            internal Key(object target,string name){Type=target.GetType();Name=name;}
            public bool Equals(Key other)=>Type==other.Type&&string.Equals(Name,other.Name,StringComparison.Ordinal);
            public override bool Equals(object other)=>other is Key key&&Equals(key);
            public override int GetHashCode(){unchecked{return Type.GetHashCode()*397^(Name==null?0:Name.GetHashCode());}}
        }
        private static readonly ConcurrentDictionary<Key,FieldInfo> fields=new ConcurrentDictionary<Key,FieldInfo>();
        private static readonly Func<Key,FieldInfo> find=Find;
        private static FieldInfo Find(Key key)=>AccessTools.Field(key.Type,key.Name)??throw new MissingFieldException(key.Type.Name,key.Name);
        private static FieldInfo Field(Key key)=>fields.GetOrAdd(key,find);
        private static class Reader<T>
        {
            internal static readonly ConcurrentDictionary<Key,Func<object,T>> Values=new ConcurrentDictionary<Key,Func<object,T>>();
            internal static readonly Func<Key,Func<object,T>> Factory=Build;
            private static Func<object,T> Build(Key key)
            {
                var field=Field(key);
                // A boxed int cannot be unboxed as float by the old helper;
                // never accidentally introduce numeric conversion here.
                if(field.FieldType.IsValueType&&typeof(T).IsValueType&&field.FieldType!=typeof(T))
                    return target=>(T)field.GetValue(target);
                try
                {
                    var target=Expression.Parameter(typeof(object),"target");
                    var owner=field.IsStatic?null:Expression.Convert(target,field.DeclaringType);
                    var access=Expression.Convert(Expression.Field(owner,field),typeof(T));
                    return Expression.Lambda<Func<object,T>>(access,target).Compile();
                }
                catch(Exception){return target=>(T)field.GetValue(target);}
            }
        }
        private static class Writer<T>
        {
            internal static readonly ConcurrentDictionary<Key,Action<object,T>> Values=new ConcurrentDictionary<Key,Action<object,T>>();
            internal static readonly Func<Key,Action<object,T>> Factory=Build;
            private static Action<object,T> Build(Key key)
            {
                var field=Field(key);
                if(field.DeclaringType.IsValueType||field.IsInitOnly||field.IsLiteral||typeof(T).IsValueType&&typeof(T)!=field.FieldType||
                   !typeof(T).IsValueType&&!field.FieldType.IsAssignableFrom(typeof(T)))
                    return (target,value)=>field.SetValue(target,value);
                try
                {
                    var target=Expression.Parameter(typeof(object),"target");var value=Expression.Parameter(typeof(T),"value");
                    var owner=field.IsStatic?null:Expression.Convert(target,field.DeclaringType);
                    var assign=Expression.Assign(Expression.Field(owner,field),Expression.Convert(value,field.FieldType));
                    return Expression.Lambda<Action<object,T>>(Expression.Block(assign,Expression.Empty()),target,value).Compile();
                }
                catch(Exception){return (target,value)=>field.SetValue(target,value);}
            }
        }
        internal static T Get<T>(object target,string name)
        {var key=new Key(target,name);return Reader<T>.Values.GetOrAdd(key,Reader<T>.Factory)(target);}
        internal static void Set<T>(object target,string name,T value)
        {var key=new Key(target,name);Writer<T>.Values.GetOrAdd(key,Writer<T>.Factory)(target,value);}
        // Null literals/dynamic objects retain reflection's original binding.
        internal static void Set(object target,string name,object value)=>Field(new Key(target,name)).SetValue(target,value);
    }
}
