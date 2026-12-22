namespace Infrastructure.Common
{
    /// <summary>
    /// Canonical values for <see cref="Error.Code"/>. Repositories, application
    /// services and the localized error mapper all share this vocabulary so a code
    /// is written once and can no longer drift between layers.
    /// </summary>
    public static class ErrorCodes
    {
        // Generic persistence results.
        public const string NotFound = "NOT_FOUND";
        public const string SaveError = "SAVE_ERROR";
        public const string FindError = "FIND_ERROR";
        public const string DeleteError = "DELETE_ERROR";
        public const string AddLogError = "ADD_LOG_ERROR";
        public const string ReferenceExists = "REFERENCE_EXISTS";
        public const string DashboardError = "DASHBOARD_ERROR";
        public const string ReportError = "REPORT_ERROR";
        public const string Concurrency = "CONCURRENCY";
        public const string UniqueViolation = "UNIQUE_VIOLATION";

        // Read failures reported by repositories.
        public const string GetAllError = "GET_ALL_ERROR";
        public const string GetFilteredError = "GET_FILTERED_ERROR";
        public const string GetActiveError = "GET_ACTIVE_ERROR";
        public const string GetExpiringError = "GET_EXPIRING_ERROR";
        public const string GetOverdueError = "GET_OVERDUE_ERROR";
        public const string GetOutstandingFinesError = "GET_OUTSTANDING_FINES_ERROR";
        public const string GetUserRentalsError = "GET_USER_RENTALS_ERROR";
        public const string GetPendingError = "GET_PENDING_ERROR";
        public const string GetUserRequestsError = "GET_USER_REQUESTS_ERROR";
        public const string GetBySubscriberError = "GET_BY_SUBSCRIBER_ERROR";
        public const string GetNotificationsError = "GET_NOTIFICATIONS_ERROR";
        public const string GetNotifiedCopiesError = "GET_NOTIFIED_COPIES_ERROR";
        public const string GetBlacklistedError = "GET_BLACKLISTED_ERROR";
        public const string GetExpiryNotificationsError = "GET_EXPIRY_NOTIFICATIONS_ERROR";
        public const string SaveExpiryNotificationError = "SAVE_EXPIRY_NOTIFICATION_ERROR";
        public const string DeleteExpiryNotificationsError = "DELETE_EXPIRY_NOTIFICATIONS_ERROR";
        public const string PublicHomeError = "PUBLIC_HOME_ERROR";

        // Write failures for rental actions and requests.
        public const string ApproveError = "APPROVE_ERROR";
        public const string RejectError = "REJECT_ERROR";
        public const string CancelError = "CANCEL_ERROR";
        public const string ReturnError = "RETURN_ERROR";
        public const string ExtendError = "EXTEND_ERROR";
        public const string PayError = "PAY_ERROR";

        // Notifications.
        public const string CountNotificationsError = "COUNT_NOTIFICATIONS_ERROR";
        public const string SaveNotificationError = "SAVE_NOTIFICATION_ERROR";
        public const string ReadNotificationError = "READ_NOTIFICATION_ERROR";
        public const string ReadNotificationsError = "READ_NOTIFICATIONS_ERROR";
        public const string DeleteNotificationsError = "DELETE_NOTIFICATIONS_ERROR";
        public const string InvalidEmail = "INVALID_EMAIL";
        public const string InvalidSubscription = "INVALID_SUBSCRIPTION";
        public const string InvalidStage = "INVALID_STAGE";

        // Member inbox.
        public const string GetMemberNotificationsError = "GET_MEMBER_NOTIFICATIONS_ERROR";
        public const string SaveMemberNotificationError = "SAVE_MEMBER_NOTIFICATION_ERROR";
        public const string ReadMemberNotificationError = "READ_MEMBER_NOTIFICATION_ERROR";
        public const string ReadMemberNotificationsError = "READ_MEMBER_NOTIFICATIONS_ERROR";
        public const string DeleteMemberNotificationsError = "DELETE_MEMBER_NOTIFICATIONS_ERROR";

        // Email outbox.
        public const string EnqueueEmailError = "ENQUEUE_EMAIL_ERROR";
        public const string ClaimEmailBatchError = "CLAIM_EMAIL_BATCH_ERROR";
        public const string MarkEmailSentError = "MARK_EMAIL_SENT_ERROR";
        public const string MarkEmailFailedError = "MARK_EMAIL_FAILED_ERROR";
        public const string CountEmailsError = "COUNT_EMAILS_ERROR";

        // Rentals.
        public const string ActiveCopies = "ACTIVE_COPIES";
        public const string InvalidCommand = "INVALID_COMMAND";
        public const string InvalidRental = "INVALID_RENTAL";
        public const string InvalidCopy = "INVALID_COPY";
        public const string CopyNotFound = "COPY_NOT_FOUND";
        public const string UserRequired = "USER_REQUIRED";
        public const string AlreadyReturned = "ALREADY_RETURNED";
        public const string Overdue = "OVERDUE";
        public const string InvalidEndDate = "INVALID_END_DATE";
        public const string MaxDurationReached = "MAX_DURATION_REACHED";
        public const string NoPenalty = "NO_PENALTY";
        public const string CreateError = "CREATE_ERROR";

        // Rental requests.
        public const string BookNotFound = "BOOK_NOT_FOUND";
        public const string BookUnavailable = "BOOK_UNAVAILABLE";
        public const string CopyUnavailable = "COPY_UNAVAILABLE";
        public const string DuplicatePending = "DUPLICATE_PENDING";
        public const string InvalidRequest = "INVALID_REQUEST";
        public const string InvalidStatus = "INVALID_STATUS";
        public const string SubscriberNotLinked = "SUBSCRIBER_NOT_LINKED";
        public const string SubscriberUnlinked = "SUBSCRIBER_UNLINKED";
        public const string CopyBookMismatch = "COPY_BOOK_MISMATCH";
        public const string CopyChanged = "COPY_CHANGED";
        public const string Forbidden = "FORBIDDEN";

        // Rental validation performed before a command reaches a repository.
        public const string SubscriberRequired = "SUBSCRIBER_REQUIRED";
        public const string SubscriberUnavailable = "SUBSCRIBER_UNAVAILABLE";
        public const string CopiesLoadFailed = "COPIES_LOAD_FAILED";
        public const string RequestSelectCopy = "REQUEST_SELECT_COPY";
        public const string TooManyCopies = "TOO_MANY_COPIES";
        public const string InvalidDateFormat = "INVALID_DATE_FORMAT";

        // Subscribers.
        public const string SubscriberNotFound = "SUBSCRIBER_NOT_FOUND";
        public const string UserNotFound = "USER_NOT_FOUND";
        public const string UserAlreadyLinked = "USER_ALREADY_LINKED";
        public const string NationalIdDuplicate = "NATIONAL_ID_DUPLICATE";
        public const string UserNotEligible = "USER_NOT_ELIGIBLE";

        // Membership applications.
        public const string InvalidBirthDate = "INVALID_BIRTH_DATE";

        // Books and copies.
        public const string InvalidBook = "INVALID_BOOK";
        public const string CoverImageInvalid = "COVER_IMAGE_INVALID";
        public const string CoverUploadFailed = "COVER_UPLOAD_FAILED";
        public const string DuplicateName = "DUPLICATE_NAME";

        // Accounts: roles.
        public const string RoleNameRequired = "ROLE_NAME_REQUIRED";
        public const string RoleNotFound = "ROLE_NOT_FOUND";
        public const string CannotRenameSystemRole = "CANNOT_RENAME_SYSTEM_ROLE";
        public const string RoleNameDuplicate = "ROLE_NAME_DUPLICATE";
        public const string CannotDeleteSystemRole = "CANNOT_DELETE_SYSTEM_ROLE";
        public const string RoleInUse = "ROLE_IN_USE";
        public const string RoleSaveFailed = "ROLE_SAVE_FAILED";
        public const string RoleUpdateFailed = "ROLE_UPDATE_FAILED";
        public const string RoleDeleteFailed = "ROLE_DELETE_FAILED";

        // Accounts: users.
        public const string UserCreateFailed = "USER_CREATE_FAILED";
        public const string UserAlreadyExists = "USER_ALREADY_EXISTS";
        public const string UserUpdateFailed = "USER_UPDATE_FAILED";
        public const string PasswordAlreadySet = "PASSWORD_ALREADY_SET";
        public const string ExternalLoginRequired = "EXTERNAL_LOGIN_REQUIRED";
        public const string CannotChangeOwnAdminRole = "CANNOT_CHANGE_OWN_ADMIN_ROLE";
        public const string CannotRemoveLastAdminRole = "CANNOT_REMOVE_LAST_ADMIN_ROLE";
        public const string CannotDeactivateLastAdmin = "CANNOT_DEACTIVATE_LAST_ADMIN";
        public const string CannotDeleteSelf = "CANNOT_DELETE_SELF";
        public const string CannotDeleteLastAdmin = "CANNOT_DELETE_LAST_ADMIN";
        public const string UserDeleteFailed = "USER_DELETE_FAILED";

        // Subscriptions.
        public const string InvalidSubscriber = "INVALID_SUBSCRIBER";
        public const string InvalidDateRange = "INVALID_DATE_RANGE";
        public const string InvalidPeriod = "INVALID_PERIOD";
        public const string InvalidAmount = "INVALID_AMOUNT";
        public const string InvalidCreatedBy = "INVALID_CREATED_BY";
        public const string StaleRequest = "STALE_REQUEST";
        public const string RenewalError = "RENEWAL_ERROR";

        // Payment intents.
        public const string UpdateError = "UPDATE_ERROR";

        // Prefix used when a <c>RentalRuleError</c> is surfaced as an error code.
        public const string RulePrefix = "RULE_";
    }
}
