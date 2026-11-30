using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using Jtext103.CFET2.Core.Attributes;
using Jtext103.CFET2.Core.Config;
using Jtext103.CFET2.Core.Event;
using Jtext103.CFET2.Core.Exception;
using Jtext103.CFET2.Core.Resource;
using Jtext103.CFET2.Core.Sample;
using Jtext103.CFET2.Core.Test.TestDummies;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Jtext103.CFET2.Core.Test.Event;

[TestClass, DoNotParallelize]
public class NoEventTests : CFET2Host
{
    private Dictionary<string, string> saved = null!;
    private int Subscriptions => ((IDictionary)typeof(EventHub).GetProperty("localSubDict", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(MyHub.EventHub)!).Count;
    private int Observations => (int)typeof(Hub).GetProperty("ObservedResourceCount", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(MyHub)!;

    [TestInitialize]
    public void Init()
    {
        saved = GlobalConfig.Get();
        GlobalConfig.AutoObserveList = new[] { new ObservationListRule(regex: "/d/.*") };
        GlobalConfig.AutoDenyList = Array.Empty<ObservationListRule>();
        GlobalConfig.ResourceObservationIntervalMs = 60000;
        HubMaster.InjectHubToModule(this);
    }

    [TestCleanup]
    public void Cleanup() { Hub.KillMaster(); GlobalConfig.Set(saved); }

    [TestMethod]
    public void ExactAndExplicitObservationSkipBeforeReadingAndCanBeDisposedRepeatedly()
    {
        var d = new Device(); MyHub.TryAddThing(d, "/", "d");
        foreach (var path in new[] { "/d/Quiet", "/d/Config", "/d/NeedsInput/4", "/d/Unsupported" })
        {
            var sub = MyHub.SubscribeResource(path, _ => Assert.Fail("Skipped callback"), "alarm");
            Assert.AreEqual(ResourceSubscriptionStatus.Skipped, sub.Status);
            Assert.AreEqual(ResourceSubscriptionReason.NoEvent, sub.ReasonCode);
            Assert.IsNull(sub.InitialValue); Assert.IsTrue(sub.Token.IsInactive);
            sub.Dispose(); sub.Token.Dispose(); MyHub.Unsubscribe(sub.Token); sub.Dispose();
        }
        var resource = MyHub.FindLocalResourceWithPath("/d/Quiet");
        Assert.IsTrue(resource.NoEvent); Assert.IsTrue(resource.Info.NoEvent);
        var result = MyHub.AcquireResourceObservation(resource);
        Assert.AreEqual(ResourceObservationReason.NoEvent, result.ReasonCode);
        Assert.IsNull(result.Handle);
        Assert.AreEqual(0, d.Reads); Assert.AreEqual(0, Observations); Assert.AreEqual(0, Subscriptions);
        using var alias = MyHub.TrySubscribeResourceWithUri("/d/Quiet", "changed", _ => { });
        Assert.AreEqual(ResourceSubscriptionStatus.Skipped, alias.Status);
    }

    [TestMethod]
    public void AutomaticObservationAndDiscoveryRetainSkippedDiagnostics()
    {
        var d = new Device(); MyHub.TryAddThing(d, "/", "d"); MyHub.StartThings();
        var quiet = MyHub.AutoObservationResults.Single(r => r.ResourcePath == "/d/Quiet");
        Assert.AreEqual(ResourceObservationReason.NoEvent, quiet.ReasonCode);
        Assert.AreEqual(0, d.Reads);
        Assert.AreEqual(1, Observations);
        Assert.IsTrue(MyHub.MatchLocalResources(new EventFilter("/d/.*", "changed")).Any(r => r.NoEvent));
    }

    [TestMethod]
    public void MixedCustomEventGroupExcludesNoEventButOrdinarySubscriptionStillReceives()
    {
        var d = new Device(); MyHub.TryAddThing(d, "/", "d");
        var ordinary = new ConcurrentQueue<EventArg>(); var resource = new ConcurrentQueue<EventArg>();
        using var raw = MyHub.Subscribe(new EventFilter("/d/.*", "alarm"), ordinary.Enqueue);
        using var group = MyHub.SubscribeResources(new EventFilter("/d/.*", "alarm"), resource.Enqueue);
        Assert.AreEqual(ResourceObservationReason.NoEvent, group.ObservationResults.Single(r => r.ResourcePath == "/d/Quiet").ReasonCode);
        MyHub.Publish("/d/Quiet", "alarm", 1);
        MyHub.Publish("/d/NeedsInput/3", "alarm", 2);
        MyHub.Publish("/d/Normal", "alarm", 3);
        Assert.IsTrue(SpinWait.SpinUntil(() => ordinary.Count == 3 && resource.Count == 1, 3000));
        Assert.AreEqual("/d/Normal", resource.Single().Source);
        Assert.IsTrue(ordinary.Single(e => e.Source == "/d/Quiet").NoEvent);
        Assert.AreEqual(0, d.Reads); Assert.AreEqual(0, Observations);
    }

    [TestMethod]
    public void AllDisabledGroupIsInactiveWhileEmptyMatchCanStillReceiveEvents()
    {
        MyHub.TryAddThing(new Device(), "/", "d");
        using var skipped = MyHub.SubscribeResources(new EventFilter("/d/(Quiet|Config)", "alarm"), _ => Assert.Fail());
        Assert.IsTrue(skipped.Token.IsInactive);
        Assert.AreEqual(ResourceSubscriptionStatus.Skipped, skipped.Status);
        Assert.AreEqual(2, skipped.ObservationResults.Count);
        Assert.AreEqual(0, Subscriptions);
        using var signal = new ManualResetEventSlim();
        using var empty = MyHub.SubscribeResources(new EventFilter("/unregistered", "alarm"), _ => signal.Set());
        MyHub.Publish("/unregistered", "alarm", 1);
        Assert.IsTrue(signal.Wait(3000));
    }

    [TestMethod]
    public void DisabledSourceDoesNotCancelAnUnmatchedSourceInTheSameGroup()
    {
        MyHub.TryAddThing(new Device(), "/", "d");
        var filter = new EventFilter("/d/Quiet", "alarm");
        filter.AddSourceAndType("/unregistered", "alarm");
        using var signal = new ManualResetEventSlim();
        using var group = MyHub.SubscribeResources(filter, e =>
        {
            Assert.AreEqual("/unregistered", e.Source);
            signal.Set();
        });
        Assert.AreEqual(ResourceSubscriptionStatus.Created, group.Status);
        Assert.AreEqual(ResourceObservationReason.NoEvent, group.ObservationResults.Single().ReasonCode);
        MyHub.Publish("/d/Quiet", "alarm", 1);
        MyHub.Publish("/unregistered", "alarm", 2);
        Assert.IsTrue(signal.Wait(3000));
    }

    [TestMethod]
    public void GetSetAndOrdinaryTransportObservationRemainAvailable()
    {
        var d = new Device(); MyHub.TryAddThing(d, "/", "d");
        Assert.AreEqual(1, MyHub.Get("/d/Quiet").GetVal<int>());
        MyHub.TrySetResourceSampleWithUri("/d/Config", 42);
        Assert.AreEqual(42, MyHub.Get("/d/Config").GetVal<int>());
        using var signal = new ManualResetEventSlim();
        using var sub = MyHub.SubscribeEventsWithObservation(new EventFilter("/d/Quiet", "changed"), _ => signal.Set());
        Assert.IsFalse(sub.Token.IsInactive); Assert.AreEqual(0, Observations);
        MyHub.PublishResource("/d/Quiet", 9); Assert.IsTrue(signal.Wait(3000));
    }

    [TestMethod]
    public void SplitConfigAndInheritedMemberExposeResourceWideMetadata()
    {
        var r = new ResourceThing(new DerivedDevice(), "d", null);
        Assert.IsTrue(r.Resources["Quiet"].NoEvent);
        var overridden = new ResourceThing(new OverrideDevice(), "overridden", null);
        Assert.IsTrue(overridden.Resources["Value"].NoEvent);
        var split = new ResourceThing(new SplitDevice(), "s", null);
        Assert.IsTrue(split.Resources["Value"].NoEvent);
        Assert.IsTrue(split.Resources["Value"].Info.NoEvent);
    }

    [TestMethod]
    public void InvalidPlacementsAndLogicalConflictsFailDuringRegistration()
    {
        foreach (var d in new Thing[] { new InvalidPlacement(), new InvalidMethod() })
            Assert.ThrowsExactly<BadThingImplementaionException>(() => new ResourceThing(d, "bad", null));
        foreach (var d in new Thing[] { new ConflictingStatus(), new ConflictingSplit(), new ReversedConflict() })
        {
            var ex = Assert.ThrowsExactly<BadThingImplementaionException>(() => new ResourceThing(d, "bad", null));
            StringAssert.Contains(ex.Message, d.GetType().FullName!);
            StringAssert.Contains(ex.Message, "Value");
            StringAssert.Contains(ex.Message, "Cfet2NoEvent and Cfet2Event");
            StringAssert.Contains(ex.Message, "remove one");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void RemoteMetadataSkipsOnlyMarkedResourcesAfterOneRead(bool noEvent)
    {
        var read = new RemoteRead { NoEvent = noEvent }; var events = new DummyEventCommunicationModule();
        MyHub.TryAddCommunicationModule(read); MyHub.TryAddCommunicationModule(events);
        using var sub = MyHub.SubscribeResource("test://localhost:99/d/Quiet", _ => { });
        Assert.AreEqual(1, read.Reads);
        Assert.AreEqual(noEvent ? 0 : 1, events.SubscribeCount);
        Assert.AreEqual(noEvent ? ResourceSubscriptionStatus.Skipped : ResourceSubscriptionStatus.Created, sub.Status);
        if (noEvent) Assert.IsNull(sub.InitialValue);
        else
        {
            Assert.IsTrue(events.LastFilter.IsResourceSubscription);
            Assert.IsNull(events.LastFilter.RequestedPerformanceLevel);
            Assert.AreEqual(0, events.LastFilter.PerformanceLevel);
        }
    }

    [TestMethod]
    public void RemoteGroupsUseSourceMetadataRatherThanLocalDirectory()
    {
        MyHub.TryAddThing(new Device(), "/", "d");
        var events = new DummyEventCommunicationModule(); MyHub.TryAddCommunicationModule(events); MyHub.StartCommunication();
        var received = new ConcurrentQueue<EventArg>();
        using var sub = MyHub.SubscribeResources(new EventFilter("/d/Quiet", "alarm") { Host = "test://localhost:99" }, received.Enqueue);
        events.EmitRemoteEvent(new EventArg("/d/Quiet", "alarm", 1.ToStatus(), "test://localhost:99") { NoEvent = true });
        events.EmitRemoteEvent(new EventArg("/d/Quiet", "alarm", 2.ToStatus(), "test://localhost:99"));
        Assert.IsTrue(SpinWait.SpinUntil(() => received.Count == 1, 3000));
        Assert.AreEqual(2, received.Single().Sample.GetVal<int>());
        Assert.IsTrue(new EventFilter(events.LastFilter).IsResourceSubscription);
    }

    [TestMethod]
    public void RemoteNoEventDoesNotHideInitialReadFailures()
    {
        MyHub.TryAddCommunicationModule(new RemoteRead { NoEvent = true, Invalid = true });
        var events = new DummyEventCommunicationModule(); MyHub.TryAddCommunicationModule(events);
        Assert.ThrowsExactly<BadResourceRequestException>(() => MyHub.SubscribeResource("test://localhost:99/d/Quiet", _ => { }));
        Assert.AreEqual(0, events.SubscribeCount);
    }

    public class Device : Thing
    {
        public int Reads;
        [Cfet2Status, Cfet2NoEvent] public int Quiet { get { Reads++; return 1; } }
        [Cfet2Config, Cfet2NoEvent] public int Config { get; set; }
        [Cfet2Status, Cfet2NoEvent] public int NeedsInput(int n) { Reads++; return n; }
        [Cfet2Status, Cfet2NoEvent] public object Unsupported { get { Reads++; return new object(); } }
        [Cfet2Status] public int Normal => 0;
    }
    public class DerivedDevice : Device { }
    public class VirtualDevice : Thing { [Cfet2Status, Cfet2NoEvent] public virtual int Value => 0; }
    public class OverrideDevice : VirtualDevice { public override int Value => 1; }
    public class SplitDevice : Thing
    {
        [Cfet2Config(ConfigAction.Get, "Value")] public int Read() => 1;
        [Cfet2Config(ConfigAction.Set, "Value"), Cfet2NoEvent] public void Write(int v) { }
    }
    public class ConflictingStatus : Thing { [Cfet2Status, Cfet2NoEvent, Cfet2Event] public int Value => 0; }
    public class ConflictingSplit : Thing
    {
        [Cfet2Config(ConfigAction.Get, "Value"), Cfet2NoEvent] public int Read() => 1;
        [Cfet2Config(ConfigAction.Set, "Value"), Cfet2Event] public void Write(int v) { }
    }
    public class ReversedConflict : Thing
    {
        [Cfet2Config(ConfigAction.Set, "Value"), Cfet2Event] public void Write(int v) { }
        [Cfet2Config(ConfigAction.Get, "Value"), Cfet2NoEvent] public int Read() => 1;
    }
    public class InvalidPlacement : Thing { [Cfet2NoEvent] public int Value => 0; }
    public class InvalidMethod : Thing { [Cfet2Method, Cfet2NoEvent] public int Value() => 0; }
    public class RemoteRead : DummyComm
    {
        public bool NoEvent, Invalid; public int Reads;
        public override ISample TryGetResourceSampleWithUri(string uri, params object[] inputs)
        {
            Reads++; var sample = new Status<int>(7) { IsValid = !Invalid };
            if (NoEvent) sample.Context["NoEvent"] = true;
            return sample;
        }
    }
}
