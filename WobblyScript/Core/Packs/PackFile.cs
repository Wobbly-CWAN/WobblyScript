namespace WobblyScript.Core
{
    internal enum Side { Server, Client, Shared, Both }

    /// <summary>Where a file came from. M4 and M6 add host-matched and cached ones.</summary>
    internal enum PackOrigin { Local }

    internal sealed class PackFile
    {
        /// <summary>Pack-relative, with '/'.</summary>
        public string Path;
        /// <summary>From the first folder.</summary>
        public Side Side;
        /// <summary>Hex SHA-256 of the bytes read.</summary>
        public string Sha256;
        public string Source;
        public int Bytes;
        public PackOrigin Origin;
    }
}
