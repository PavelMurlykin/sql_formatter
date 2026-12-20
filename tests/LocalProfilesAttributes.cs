using Xunit;

internal static class LocalProfilesFixture
{
#if LOCAL_PROFILES_AVAILABLE
    internal static bool Available => true;
#else
    internal static bool Available => false;
#endif
    internal const string SkipReason = "Local reference profiles are unavailable. See examples/profiles/README.md.";
}

internal sealed class LocalProfilesFactAttribute : FactAttribute
{
    public LocalProfilesFactAttribute()
    {
        if (!LocalProfilesFixture.Available) Skip = LocalProfilesFixture.SkipReason;
    }
}

internal sealed class LocalProfilesTheoryAttribute : TheoryAttribute
{
    public LocalProfilesTheoryAttribute()
    {
        if (!LocalProfilesFixture.Available) Skip = LocalProfilesFixture.SkipReason;
    }
}
