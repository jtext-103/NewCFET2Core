using System;

namespace Jtext103.CFET2.Core.Attributes
{
    /// <summary>Excludes a Status or Config from resource subscriptions and automatic observation.
    /// Ordinary event publication and subscriptions remain available.</summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class Cfet2NoEventAttribute : Attribute
    {
    }
}
