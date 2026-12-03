using System;
using PMR;

namespace UnityEngine { public static class Debug { public static bool isDebugBuild = true; } }
internal static class EnvironmentProgram
{
    public static void Main(string[] args)
    {
        if (PMR_Environment.Target.ToString() != args[0] || PMR_Environment.IsEditor != bool.Parse(args[1]) ||
            PMR_Environment.IsIl2Cpp != bool.Parse(args[2]) || !PMR_Environment.IsDevelopmentBuild)
            throw new Exception("Unexpected compiled environment");
        Console.WriteLine("Environment passed: " + string.Join(" / ", args));
    }
}
