namespace Opdsy.Server.Auth;

public static class AuthConstants
{
    public const string Scheme = "Basic";
    public const string CookieScheme = "OpdsyCookie";
    public const string DefaultScheme = "Opdsy";
    public const string SessionCookieName = "opdsy.session";
    public const string AntiforgeryCookieName = "opdsy.csrf";
    public const string AntiforgeryHeaderName = "X-CSRF-TOKEN";
    public const string StampClaim = "opdsy:stamp";
    public const string ApiPrefix = "/api";
    public const string OpenApiPrefix = "/openapi";
    public const string ApiReferencePrefix = "/scalar";
    public const string AdminRole = "admin";
    public const string ReaderRole = "reader";
    public const string AdminPolicy = "opdsy-admin";
    public const string SessionPolicy = "opdsy-session";
    public const string CredentialClaim = "opdsy:credential";
    public const string AuthenticationDocumentPath = "/opds/auth";
    public const string AuthenticationDocumentMediaType = "application/opds-authentication+json";
    public const string AuthenticationDocumentRel = "http://opds-spec.org/auth/document";
    public const string BasicAuthenticationType = "http://opds-spec.org/auth/basic";
}

public static class RateLimitPolicies
{
    public const string Authentication = "authentication";
    public const string Search = "search";
    public const string Pages = "pages";
    public const string Admin = "admin";
}

public static class AuditEventTypes
{
    public const string SetupCompleted = "setup.completed";
    public const string SetupRejected = "setup.rejected";
    public const string BootstrapAdminCreated = "bootstrap.admin-created";
    public const string AuthenticationFailed = "auth.failed";
    public const string AuthenticationLockedOut = "auth.locked-out";
    public const string AuthenticationSucceeded = "auth.succeeded";
    public const string UserCreated = "user.created";
    public const string AppPasswordCreated = "app-password.created";
    public const string AppPasswordRevoked = "app-password.revoked";
    public const string LibraryAccessChanged = "library-access.changed";
    public const string UserLibraryAccessChanged = "user.library-access-changed";
    public const string SessionStarted = "session.started";
    public const string SessionEnded = "session.ended";
    public const string SessionRefused = "session.refused";
    public const string UserUpdated = "user.updated";
    public const string UserPasswordChanged = "user.password-changed";
    public const string UserDeleted = "user.deleted";
    public const string AntiforgeryRejected = "antiforgery.rejected";
    public const string DataExported = "data.exported";
    public const string DataImported = "data.imported";
    public const string CollectionCreated = "collection.created";
    public const string CollectionUpdated = "collection.updated";
    public const string CollectionDeleted = "collection.deleted";
    public const string UploadAccepted = "upload.accepted";
    public const string UploadRejected = "upload.rejected";
    public const string DuplicateDeleted = "duplicate.deleted";
    public const string PublicationDeleted = "publication.deleted";
    public const string DuplicateAuthorsMerged = "duplicate.authors-merged";
    public const string MissingFilesCleared = "files.missing-cleared";
    public const string BackupCreated = "backup.created";
    public const string BackupDeleted = "backup.deleted";
    public const string BackupRetentionChanged = "backup.retention-changed";
    public const string AuditRetentionChanged = "audit.retention-changed";
    public const string LogRetentionChanged = "logs.retention-changed";
    public const string MetadataSettingsChanged = "metadata.settings-changed";
    public const string MetadataApplied = "metadata.applied";
    public const string MetadataLocksChanged = "metadata.locks-changed";
    public const string MetadataJobQueued = "metadata.job-queued";
    public const string MetadataSuggestionScanStarted = "metadata.suggestion-scan-started";
    public const string MetadataSuggestionDismissed = "metadata.suggestion-dismissed";
    public const string MetadataFileWritten = "metadata.file-written";
    public const string ContributorMetadataRefreshed = "contributor.metadata-refreshed";
    public const string SettingsChanged = "settings.changed";
    public const string DictionaryInstalled = "dictionary.installed";
    public const string DictionaryRemoved = "dictionary.removed";
    public const string VoicePackInstalled = "voice.pack-installed";
    public const string VoicePackRemoved = "voice.pack-removed";
    public const string VoiceInstalled = "voice.installed";
    public const string VoiceRemoved = "voice.removed";
    public const string DefaultVoiceChanged = "voice.default-changed";
}
