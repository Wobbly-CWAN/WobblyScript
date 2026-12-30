using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace WobblyScript.ApiCheck
{
    /// <summary>
    /// The types and members of a DLL as lines of text, read without loading it: what it offers, and what it uses of
    /// another. The same member gives the same line on both sides.
    /// </summary>
    internal static class Metadata
    {
        private sealed class Names : ISignatureTypeProvider<string, object>
        {
            public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
            public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle handle, byte rawTypeKind) => Name(r, handle);
            public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle handle, byte rawTypeKind) => Name(r, handle);
            public string GetTypeFromSpecification(MetadataReader r, object context, TypeSpecificationHandle handle, byte rawTypeKind) =>
                r.GetTypeSpecification(handle).DecodeSignature(this, context);
            public string GetSZArrayType(string elementType) => elementType + "[]";
            public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[" + new string(',', shape.Rank - 1) + "]";
            public string GetByReferenceType(string elementType) => elementType + "&";
            public string GetPointerType(string elementType) => elementType + "*";
            public string GetPinnedType(string elementType) => elementType;
            public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;
            public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr";
            public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) =>
                genericType + "<" + string.Join(",", typeArguments) + ">";
            public string GetGenericTypeParameter(object context, int index) => "!" + index;
            public string GetGenericMethodParameter(object context, int index) => "!!" + index;
        }

        private static readonly Names Provider = new Names();

        private static string Name(MetadataReader r, TypeDefinitionHandle handle)
        {
            var t = r.GetTypeDefinition(handle);
            var outer = t.GetDeclaringType();
            return outer.IsNil ? Join(r.GetString(t.Namespace), r.GetString(t.Name)) : Name(r, outer) + "+" + r.GetString(t.Name);
        }

        private static string Name(MetadataReader r, TypeReferenceHandle handle)
        {
            var t = r.GetTypeReference(handle);
            return t.ResolutionScope.Kind == HandleKind.TypeReference
                ? Name(r, (TypeReferenceHandle)t.ResolutionScope) + "+" + r.GetString(t.Name)
                : Join(r.GetString(t.Namespace), r.GetString(t.Name));
        }

        private static string Join(string ns, string name) => ns.Length == 0 ? name : ns + "." + name;

        private static string Method(string type, string name, bool isStatic, MethodSignature<string> s) =>
            (isStatic ? "static " : "") + "method " + type + "::" + name +
            (s.GenericParameterCount > 0 ? "`" + s.GenericParameterCount : "") +
            "(" + string.Join(",", s.ParameterTypes) + "):" + s.ReturnType;

        private static string Field(string type, string name, string of) => "field " + type + "::" + name + ":" + of;

        /// <summary>Every public and protected type and member, and each type's base under "extends".</summary>
        public static SortedSet<string> Public(Stream dll)
        {
            var lines = new SortedSet<string>(StringComparer.Ordinal);
            using (var pe = new PEReader(dll))
            {
                var r = pe.GetMetadataReader();
                foreach (var handle in r.TypeDefinitions)
                {
                    if (!Visible(r, handle)) continue;
                    var t = r.GetTypeDefinition(handle);
                    var type = Name(r, handle);
                    lines.Add("type " + type + ((t.Attributes & TypeAttributes.Interface) != 0 ? " interface" : ""));
                    if (!t.BaseType.IsNil) lines.Add("extends " + type + ":" + Base(r, t.BaseType));
                    foreach (var i in t.GetInterfaceImplementations())
                        lines.Add("implements " + type + ":" + Base(r, r.GetInterfaceImplementation(i).Interface));
                    foreach (var m in t.GetMethods())
                    {
                        var method = r.GetMethodDefinition(m);
                        var access = method.Attributes & MethodAttributes.MemberAccessMask;
                        if (access != MethodAttributes.Public && access != MethodAttributes.Family && access != MethodAttributes.FamORAssem)
                            continue;
                        lines.Add(Method(type, r.GetString(method.Name), (method.Attributes & MethodAttributes.Static) != 0,
                            method.DecodeSignature(Provider, null)));
                    }
                    foreach (var f in t.GetFields())
                    {
                        var field = r.GetFieldDefinition(f);
                        var access = field.Attributes & FieldAttributes.FieldAccessMask;
                        if (access != FieldAttributes.Public && access != FieldAttributes.Family && access != FieldAttributes.FamORAssem)
                            continue;
                        var line = Field(type, r.GetString(field.Name), field.DecodeSignature(Provider, null));
                        // A constant is compiled into its users: an enum member that moves changes them.
                        // MyPluginInfo's are the version and the toolkit asked for: they change with each release.
                        var value = field.GetDefaultValue();
                        if (!value.IsNil && !type.EndsWith(".MyPluginInfo", StringComparison.Ordinal))
                            line += "=" + BitConverter.ToString(r.GetBlobBytes(r.GetConstant(value).Value));
                        lines.Add(line);
                    }
                }
            }
            return lines;
        }

        private static string Base(MetadataReader r, EntityHandle handle)
        {
            switch (handle.Kind)
            {
                case HandleKind.TypeDefinition: return Name(r, (TypeDefinitionHandle)handle);
                case HandleKind.TypeReference: return Name(r, (TypeReferenceHandle)handle);
                default: return r.GetTypeSpecification((TypeSpecificationHandle)handle).DecodeSignature(Provider, null);
            }
        }

        private static bool Visible(MetadataReader r, TypeDefinitionHandle handle)
        {
            var t = r.GetTypeDefinition(handle);
            var access = t.Attributes & TypeAttributes.VisibilityMask;
            if (access == TypeAttributes.Public) return true;
            return (access == TypeAttributes.NestedPublic || access == TypeAttributes.NestedFamily) && Visible(r, t.GetDeclaringType());
        }

        /// <summary>Every type and member <paramref name="dll"/> uses of the assembly <paramref name="of"/>.</summary>
        public static SortedSet<string> Uses(Stream dll, string of)
        {
            var lines = new SortedSet<string>(StringComparer.Ordinal);
            using (var pe = new PEReader(dll))
            {
                var r = pe.GetMetadataReader();
                foreach (var handle in r.TypeReferences)
                    if (From(r, handle, of)) lines.Add("type " + Name(r, handle));
                foreach (var handle in r.MemberReferences)
                {
                    var member = r.GetMemberReference(handle);
                    var type = Parent(r, member.Parent, of);
                    if (type == null) continue;
                    var name = r.GetString(member.Name);
                    if (member.GetKind() == MemberReferenceKind.Field)
                        lines.Add(Field(type, name, member.DecodeFieldSignature(Provider, null)));
                    else
                    {
                        var s = member.DecodeMethodSignature(Provider, null);
                        lines.Add(Method(type, name, !s.Header.IsInstance, s));
                    }
                }
            }
            return lines;
        }

        private static bool From(MetadataReader r, TypeReferenceHandle handle, string of)
        {
            var scope = r.GetTypeReference(handle).ResolutionScope;
            if (scope.Kind == HandleKind.TypeReference) return From(r, (TypeReferenceHandle)scope, of);
            return scope.Kind == HandleKind.AssemblyReference &&
                r.GetString(r.GetAssemblyReference((AssemblyReferenceHandle)scope).Name) == of;
        }

        // The type a member reference is on, when it is one of that assembly's, generic ones by their definition.
        private static string Parent(MetadataReader r, EntityHandle parent, string of)
        {
            if (parent.Kind == HandleKind.TypeReference)
                return From(r, (TypeReferenceHandle)parent, of) ? Name(r, (TypeReferenceHandle)parent) : null;
            if (parent.Kind != HandleKind.TypeSpecification) return null;
            var spec = r.GetTypeSpecification((TypeSpecificationHandle)parent).DecodeSignature(Provider, null);
            var open = spec.Split('<')[0];
            return r.TypeReferences.Any(t => From(r, t, of) && Name(r, t) == open) ? open : null;
        }
    }
}
