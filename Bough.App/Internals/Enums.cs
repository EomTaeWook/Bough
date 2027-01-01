namespace Bough.App.Internals
{
    public enum AppearanceThemeMode
    {
        Light,
        Dark,
        System
    }

    public enum StringLanguage
    {
        Korean,
        English
    }

    public enum ConflictStageOutcome
    {
        Succeeded,
        NoLongerConflicted,
        FileChanged,
        IncompleteResolution,
        UnresolvedResolution,
        Canceled,
        Failed,
        RefreshFailed,
        IndexChanged,
        SavedNotStaged,
        DeletedNotStaged
    }

    internal enum HistoryReferenceKind
    {
        CurrentBranch,
        LocalBranch,
        RemoteBranch,
        Tag,
        Other
    }

    public enum HistoryCommitSelectionOutcome
    {
        Found,
        NotFoundInScope,
        Failed,
        Superseded
    }

    public enum ReferenceTreeNodeKind
    {
        Section,
        Branch,
        Tag,
        Remote,
        RemoteBranch,
        Stash,
        Submodule,
        Empty
    }

    public enum RemoteOperationOutcome
    {
        None,
        Running,
        Succeeded,
        Failed,
        Canceled,
        PartiallySucceeded,
        RefreshFailed,
        NoNewCommits
    }

    public enum RemoteOperationKind
    {
        Fetch,
        Pull,
        Push
    }

    public enum LargeFileChoice
    {
        Cancel,
        Continue,
        UseLfs
    }

    public enum StashMutationKind
    {
        Save,
        Apply,
        Pop,
        Drop
    }

    public enum GitExecutableActionKind
    {
        Verified,
        Saved
    }

    public enum GitSettingsDisplayTarget
    {
        Appearance,
        Language,
        Status,
        Account,
        AccountSummary
    }
}
