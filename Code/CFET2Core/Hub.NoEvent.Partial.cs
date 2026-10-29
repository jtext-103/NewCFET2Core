using System;
using Jtext103.CFET2.Core.Event;
using Jtext103.CFET2.Core.Sample;

namespace Jtext103.CFET2.Core
{
    public partial class Hub
    {
        private ResourceSubscription SkipResourceSubscription(string path)
        {
            const string reason = "Resource subscriptions are disabled by Cfet2NoEvent.";
            logger.Warn($"Subscription Skipped for {path}: {reason}");
            return new ResourceSubscription(Token.CreateInactive(), null,
                ResourceSubscriptionStatus.Skipped, ResourceSubscriptionReason.NoEvent, reason);
        }

        private static bool HasNoEventMetadata(ISample sample)
        {
            return sample != null && sample.Context.TryGetValue("NoEvent", out var value) &&
                bool.TryParse(value?.ToString(), out var noEvent) && noEvent;
        }
    }
}
