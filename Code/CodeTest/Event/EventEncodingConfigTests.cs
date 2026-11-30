using System;
using System.IO;
using Jtext103.CFET2.Core.Config;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Jtext103.CFET2.Core.Test.Event
{
    [TestClass]
    [DoNotParallelize]
    public class EventEncodingConfigTests
    {
        [TestMethod]
        [DataRow("", "json", 0)]
        [DataRow(",\"encoding\":\"messagepack\"", "messagepack", 0)]
        [DataRow(",\"PerformanceLevel\":1", "json", 1)]
        [DataRow(",\"encoding\":\"messagepack\",\"PerformanceLevel\":1", "messagepack", 1)]
        public void PopulateAppliesEachOptionalSetting(string fields, string encoding, int level)
        {
            WithConfig(fields, path =>
            {
                var previous = GlobalConfig.Get();
                previous["encoding"] = "messagepack";
                previous["PerformanceLevel"] = "1";
                GlobalConfig.Set(previous);
                GlobalConfig.Populate(path);
                Assert.AreEqual(encoding, GlobalConfig.EventEncoding);
                Assert.AreEqual(level, GlobalConfig.EventPerformanceLevel);
                Assert.AreEqual(encoding, GlobalConfig.Get()["encoding"]);
                Assert.AreEqual(level.ToString(), GlobalConfig.Get()["PerformanceLevel"]);
            });
        }

        [TestMethod]
        [DataRow(",\"encoding\":\"xml\"", "encoding")]
        [DataRow(",\"encoding\":null", "encoding")]
        [DataRow(",\"PerformanceLevel\":2", "PerformanceLevel")]
        [DataRow(",\"PerformanceLevel\":\"1\"", "PerformanceLevel")]
        public void PopulateRejectsInvalidSettings(string fields, string field)
        {
            WithConfig(fields, path =>
            {
                var previous = GlobalConfig.Get();
                var error = Assert.ThrowsExactly<ArgumentException>(() => GlobalConfig.Populate(path));
                Assert.AreEqual(field, error.ParamName);
                Assert.AreEqual(previous["encoding"], GlobalConfig.EventEncoding);
                Assert.AreEqual(previous["PerformanceLevel"], GlobalConfig.EventPerformanceLevel.ToString());
            });
        }

        private static void WithConfig(string fields, Action<string> check)
        {
            var previous = GlobalConfig.Get();
            var path = Path.GetTempFileName();
            try
            {
                File.WriteAllText(path, "{\"IP\":\"http://localhost\",\"Port\":\"8000\",\"Accept\":\"Json\"" + fields + "}");
                check(path);
            }
            finally
            {
                GlobalConfig.Set(previous);
                File.Delete(path);
            }
        }
    }
}
