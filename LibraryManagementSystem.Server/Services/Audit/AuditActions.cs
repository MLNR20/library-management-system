namespace LibraryManagementSystem.Server.Services.Audit
{
    public static class AuditActions
    {
        public const string Login = "Auth.Login";
        public const string LoginFailed = "Auth.LoginFailed";
        public const string Logout = "Auth.Logout";
        public const string Register = "Auth.Register";
        public const string TokenRefreshReused = "Auth.RefreshReuse";
        public const string SessionRevoked = "Session.Revoked";
        public const string PasswordResetRequested = "Auth.PasswordResetRequested";
        public const string PasswordReset = "Auth.PasswordReset";
        public const string TwoFactorEnabled = "Auth.TwoFactorEnabled";
        public const string TwoFactorDisabled = "Auth.TwoFactorDisabled";
        public const string RecoveryCodesReplaced = "Auth.RecoveryCodesReplaced";
        public const string DeviceTrusted = "Auth.DeviceTrusted";
        public const string DeviceRemoved = "Auth.DeviceRemoved";

        public const string RoleCreated = "Role.Created";
        public const string RoleRenamed = "Role.Renamed";
        public const string RoleDeleted = "Role.Deleted";

        public const string RoleAssigned = "User.RoleAssigned";
        public const string RoleRemoved = "User.RoleRemoved";

        public const string ClockIn = "Clock.In";
        public const string ClockOut = "Clock.Out";

        public const string BookBorrowed = "Borrowing.Borrowed";
        public const string BookReturned = "Borrowing.Returned";
        public const string BookFound = "Borrowing.FoundAndReturned";
        public const string BookReturnRequested = "Borrowing.ReturnRequested";

        public const string BookReserved = "BookReservation.Reserved";
        public const string BookReservationCancelled = "BookReservation.Cancelled";
        public const string BookCollected = "BookReservation.Collected";

        public const string PenaltyFeeIssued = "PenaltyFee.Issued";
        public const string PenaltyFeeUpdated = "PenaltyFee.Updated";
        public const string PenaltyFeeDeleted = "PenaltyFee.Deleted";
        public const string PenaltyFeeCleared = "PenaltyFee.Cleared";

        public const string TableRequested = "Table.Requested";
        public const string TableApproved = "Table.Approved";
        public const string TableRejected = "Table.Rejected";
        public const string TableCancelled = "Table.Cancelled";

        public const string RoomRequested = "Room.Requested";
        public const string RoomApproved = "Room.Approved";
        public const string RoomRejected = "Room.Rejected";
        public const string RoomCancelled = "Room.Cancelled";

        public const string UserActivated = "User.Activated";
        public const string UserDeactivated = "User.Deactivated";
        public const string UserRemovedFromFirebase = "User.RemovedFromFirebase";

        // Catalogue changes are recorded by AuditSaveChangesInterceptor as "{Entity}.Created|Updated|Deleted".
    }
}
