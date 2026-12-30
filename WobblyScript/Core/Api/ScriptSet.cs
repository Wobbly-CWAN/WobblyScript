namespace WobblyScript
{
    /// <summary>
    /// One write of a property, given to its setter. The readers check the value and write the error the script gets
    /// themselves. It is over when the setter returns.
    /// </summary>
    public sealed class ScriptSet
    {
        internal ScriptSet() { }

        /// <summary>As on <see cref="ScriptCall"/>.</summary>
        public ScriptContext Script => null;
        public bool ForPlayer => false;
        public bool Require(string capability) => false;
        public void Warn(string text) { }

        /// <summary>The value as it is; never nil when a script sets it.</summary>
        public ScriptValue Value => ScriptValue.Nil;

        public bool Color(out ScriptColor c)
        {
            c = default;
            return false;
        }

        public bool Number(double min, double max, out double n)
        {
            n = 0;
            return false;
        }

        public bool Flag(out bool on)
        {
            on = false;
            return false;
        }

        public bool Text(int max, out string text)
        {
            text = null;
            return false;
        }

        public bool OneOf(out string text, params string[] words)
        {
            text = null;
            return false;
        }

        public void Error(string text) { }
    }
}
