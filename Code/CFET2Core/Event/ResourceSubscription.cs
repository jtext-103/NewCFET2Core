using System;
using Jtext103.CFET2.Core.Sample;

namespace Jtext103.CFET2.Core.Event
{
    public enum ResourceSubscriptionStatus { Created, Skipped }
    public enum ResourceSubscriptionReason { None, NoEvent }

    /// <summary>A resource subscription request result. Skipped results have no initial value
    /// and an inactive token. Created does not imply remote acknowledgement.</summary>
    public class ResourceSubscription : IDisposable
    {
        public ResourceSubscription(Token token, ISample initialValue)
            : this(token, initialValue, ResourceSubscriptionStatus.Created, ResourceSubscriptionReason.None, null) { }

        internal ResourceSubscription(Token token, ISample initialValue, ResourceSubscriptionStatus status,
            ResourceSubscriptionReason reasonCode, string reason)
        {
            Status = status;
            ReasonCode = reasonCode;
            Reason = reason;
            Token = token;
            InitialValue = initialValue;
        }

        public ResourceSubscriptionStatus Status { get; }
        public ResourceSubscriptionReason ReasonCode { get; }
        public string Reason { get; }

        public Token Token { get; }

        public ISample InitialValue { get; }

        public void Dispose()
        {
            Token.Dispose();
        }
    }
}
