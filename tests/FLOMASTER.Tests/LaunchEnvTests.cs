using System.Collections.Generic;
using FLOMASTER.Services;
using Xunit;

namespace FLOMASTER.Tests
{
    public class LaunchEnvTests
    {
        [Fact]
        public void ParseEnv_ReadsKeyValuePairs()
        {
            var env = LaunchService.ParseEnv("OCIO_ACTIVE_VIEWS=right\nPATH_ADD=D:\\tools");
            Assert.Equal(2, env.Count);
            Assert.Equal("OCIO_ACTIVE_VIEWS", env[0].Key);
            Assert.Equal("right", env[0].Value);
            Assert.Equal("PATH_ADD", env[1].Key);
            Assert.Equal(@"D:\tools", env[1].Value);
        }

        [Fact]
        public void ParseEnv_ValueMayContainEquals()
        {
            var env = LaunchService.ParseEnv("FLAG=a=b=c");
            Assert.Single(env);
            Assert.Equal("FLAG", env[0].Key);
            Assert.Equal("a=b=c", env[0].Value);
        }

        [Fact]
        public void ParseEnv_SkipsEmptyAndBrokenLines()
        {
            var env = LaunchService.ParseEnv("\n  \nNO_EQUALS_HERE\nOK=1\r\n=x\n");
            Assert.Single(env);
            Assert.Equal("OK", env[0].Key);
            Assert.Equal("1", env[0].Value);
        }

        [Fact]
        public void ParseEnv_TrimsSpacesAroundKeyAndValue()
        {
            var env = LaunchService.ParseEnv("  KEY  =  value  ");
            Assert.Single(env);
            Assert.Equal("KEY", env[0].Key);
            Assert.Equal("value", env[0].Value);
        }

        [Fact]
        public void ParseEnv_EmptyInput_GivesEmptyList()
        {
            Assert.Empty(LaunchService.ParseEnv(""));
            Assert.Empty(LaunchService.ParseEnv(null!));
        }

        [Fact]
        public void ExpandEnvValue_AppendMarkerReplacesWithCurrent()
        {
            // конвенция Houdini: «&» = текущее значение процесса-родителя
            Assert.Equal(@"D:\tools;C:\old", LaunchService.ExpandEnvValue(@"D:\tools;&", @"C:\old"));
            Assert.Equal(@"C:\old;D:\tools", LaunchService.ExpandEnvValue(@"&;D:\tools", @"C:\old")); // в середине
            Assert.Equal("aXbXc", LaunchService.ExpandEnvValue("a&b&c", "X")); // несколько & — все
            Assert.Equal("only", LaunchService.ExpandEnvValue("only", @"C:\old")); // без & — полная замена
        }

        [Fact]
        public void ExpandEnvValue_EmptyCurrent_CollapsesMarker()
        {
            Assert.Equal(@"D:\tools;", LaunchService.ExpandEnvValue(@"D:\tools;&", null));
            Assert.Equal("", LaunchService.ExpandEnvValue("&", ""));
        }

        [Fact]
        public void ApplyEnv_WritesChildEnvironment_WithoutRealProcess()
        {
            var psi = new System.Diagnostics.ProcessStartInfo { FileName = "app.exe", UseShellExecute = false };
            psi.EnvironmentVariables["HOUDINI_PATH"] = @"C:\old";
            LaunchService.ApplyEnv(psi, "HOUDINI_PATH=D:\\tools;&\nNEW_VAR=x");
            Assert.Equal(@"D:\tools;C:\old", psi.EnvironmentVariables["HOUDINI_PATH"]);
            Assert.Equal("x", psi.EnvironmentVariables["NEW_VAR"]);
        }

        [Fact]
        public void ApplyEnv_FreshVarWithMarker_MarkerCollapses()
        {
            var psi = new System.Diagnostics.ProcessStartInfo { FileName = "app.exe", UseShellExecute = false };
            LaunchService.ApplyEnv(psi, "FRESH=a&b");
            Assert.Equal("ab", psi.EnvironmentVariables["FRESH"]);
        }
    }
}
