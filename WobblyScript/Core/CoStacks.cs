using System;
using System.Reflection;
using System.Runtime.Serialization;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// MoonSharp gives each coroutine two 131,072-slot arrays, 2 MB of them. Packs of 1.2 get theirs made with smaller ones,
    /// through MoonSharp's private members. Where one of those is missing, coroutines stay as MoonSharp makes them.
    /// </summary>
    internal sealed class CoStacks
    {
        public static readonly CoStacks Shared = new CoStacks(null);

        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly;
        private readonly FieldInfo coProcessor, mainProcessor, valueStack, callStack, valueStore, valueHead, callStore, callHead, callSource, callFlags;
        private readonly ConstructorInfo newValue, newCall;
        private readonly MethodInfo recycle;
        private readonly Type processor;
        private readonly string hide;

        /// <summary>The first private member that wasn't found, or null.</summary>
        public string Missing { get; }
        public bool Small => Missing == null;

        /// <param name="hide">A member name treated as missing, for the gates.</param>
        public CoStacks(string hide)
        {
            this.hide = hide;
            string asked = null;
            try
            {
                var assembly = typeof(Script).Assembly;
                processor = Need(assembly.GetType("MoonSharp.Interpreter.Execution.VM.Processor"), asked = "Processor");
                var callItem = Need(assembly.GetType("MoonSharp.Interpreter.Execution.VM.CallStackItem"), asked = "CallStackItem");
#pragma warning disable CWAN006 // MoonSharp's own fields, not the game's: real fields on both platforms
                coProcessor = Field(typeof(Coroutine), asked = "m_Processor");
                mainProcessor = Field(typeof(Script), asked = "m_MainProcessor");
#pragma warning restore CWAN006
                valueStack = Field(processor, asked = "m_ValueStack");
                callStack = Field(processor, asked = "m_ExecutionStack");
                valueStore = Field(valueStack.FieldType, asked = "m_Storage");
                valueHead = Field(valueStack.FieldType, asked = "m_HeadIdx");
                callStore = Field(callStack.FieldType, asked = "m_Storage");
                callHead = Field(callStack.FieldType, asked = "m_HeadIdx");
                callSource = Field(callItem, asked = "CallingSourceRef");
                callFlags = Field(callItem, asked = "Flags");
                newValue = Need(valueStack.FieldType.GetConstructor(new[] { typeof(int) }), asked = "FastStack(int)");
                newCall = Need(callStack.FieldType.GetConstructor(new[] { typeof(int) }), asked = "FastStack(int)");
                recycle = Need(processor.GetMethod(asked = "Coroutine_Recycle", Any, null, new[] { processor, typeof(Closure) }, null), asked);
                if (valueStore.FieldType != typeof(DynValue[])) Need<Type>(null, asked = "m_Storage");
                // The members can be there and still not work together in another MoonSharp: one trial, with a wait in it.
                asked = "Coroutine_Recycle that works";
                var trial = new Script(CoreModules.Coroutine);
                var co = Create(trial, trial.LoadString("local a = coroutine.yield(1) return a + 1")).Coroutine;
                bool works = co.Resume().Number == 1 && !Entered(co) && Use(co).ValueRoom == Limits.ValueSlots && co.Resume(DynValue.NewNumber(2)).Number == 3;
                Need(works ? trial : null, asked);
            }
            catch (Exception) { Missing = asked; }
        }

        private FieldInfo Field(Type type, string name) => Need(type.GetField(name, Any), name);

        private T Need<T>(T found, string name) where T : class => found == null || name == hide ? throw new MissingMemberException(name) : found;

        public DynValue Create(Script script, DynValue fn)
        {
            if (!Small || fn.Type != DataType.Function) return script.CreateCoroutine(fn);
            // A processor that only carries the two stacks: MoonSharp's own recycling takes them from it, so the
            // 2 MB pair is never allocated.
            var shell = FormatterServices.GetUninitializedObject(processor);
            valueStack.SetValue(shell, newValue.Invoke(new object[] { Limits.ValueSlots }));
            callStack.SetValue(shell, newCall.Invoke(new object[] { Limits.CallSlots }));
            return (DynValue)recycle.Invoke(shell, new[] { mainProcessor.GetValue(script), fn.Function });
        }

        /// <summary>Whether C# has called Lua since the coroutine's resume: a frame above the first is an entry point.</summary>
        public bool Entered(Coroutine co)
        {
            if (!Small) return false;
            object c = callStack.GetValue(coProcessor.GetValue(co));
            var frames = (object[])callStore.GetValue(c);
            for (int i = (int)callHead.GetValue(c) - 1; i > 0; i--)
                if ((Convert.ToInt32(callFlags.GetValue(frames[i])) & 1) != 0) return true;
            return false;
        }

        /// <summary>Slots in use and there, of a coroutine that has a processor.</summary>
        public (int Values, int Calls, int ValueRoom, int CallRoom) Use(Coroutine co)
        {
            var p = coProcessor.GetValue(co);
            object v = valueStack.GetValue(p), c = callStack.GetValue(p);
            return ((int)valueHead.GetValue(v), (int)callHead.GetValue(c), ((Array)valueStore.GetValue(v)).Length, ((Array)callStore.GetValue(c)).Length);
        }

        /// <summary>
        /// Whether a raw exception is this coroutine running out of stack: then its head is at or past the end of an array.
        /// Null when it is something else; otherwise the text for the script's author.
        /// </summary>
        public string Overflow(Coroutine co, Exception raw)
        {
            if (!Small || !(raw is IndexOutOfRangeException || raw is ArgumentException)) return null;
            var p = coProcessor.GetValue(co);
            if (p == null) return null;
            var u = Use(co);
            // Taking a full stack down by several slots fails too (MoonSharp clears one too many), with the head already lower.
            if (u.Values < u.ValueRoom && u.Calls < u.CallRoom && !FromEngine(raw)) return null;
            string where = "";
            try
            {
                var calls = (object[])callStore.GetValue(callStack.GetValue(p));
                var source = callSource.GetValue(calls[Math.Min(u.Calls, calls.Length) - 1]) as MoonSharp.Interpreter.Debugging.SourceRef;
                if (source != null) where = source.FormatLocation(co.OwnerScript) + ": ";
            }
            catch (Exception) { }
            return where + "stack overflow (a function that keeps calling itself?)";
        }

        private static bool FromEngine(Exception raw)
        {
            foreach (var line in (raw.StackTrace ?? "").Split('\n'))
                if (line.Contains("MoonSharp.")) return line.Contains(".FastStack") || line.Contains(".Processor.");
            return false;
        }
    }
}
