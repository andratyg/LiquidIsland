using System;
using System.Reflection;

namespace Tyg
{
    // Official builds carry a stamp that only the andratyg/LiquidIsland Actions run adds
    // (see .github/workflows/build.yml); local and forked builds have none
    static class BuildMark
    {
        public const string Repo = "andratyg/LiquidIsland";
        static string stamp;
        static bool read;

        // "andratyg/LiquidIsland@<commit>#<run>", or "" when absent
        public static string Stamp
        {
            get
            {
                if (read) return stamp;
                read = true;
                stamp = "";
                try
                {
                    foreach (AssemblyMetadataAttribute a in typeof(BuildMark).Assembly.GetCustomAttributes(typeof(AssemblyMetadataAttribute), false))
                        if (a.Key == "tyg.build" && a.Value != null) stamp = a.Value;
                }
                catch (Exception ex) { Log.Write("build mark: " + ex.Message); }
                return stamp;
            }
        }

        public static bool Official { get { return Stamp.StartsWith(Repo + "@", StringComparison.Ordinal); } }

        // Short commit of an official build
        public static string Commit
        {
            get
            {
                if (!Official) return "";
                string rest = Stamp.Substring(Repo.Length + 1);
                int hash = rest.IndexOf('#');
                if (hash >= 0) rest = rest.Substring(0, hash);
                return rest.Length > 7 ? rest.Substring(0, 7) : rest;
            }
        }
    }
}
