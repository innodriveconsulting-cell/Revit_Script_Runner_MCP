using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;

namespace ScriptRunner.Core.Security;

/// <summary>Builds access-control lists that grant access only to the current Windows user.</summary>
public static class UserOnlyAcl
{
    /// <summary>Gets the security identifier of the current Windows user.</summary>
    public static SecurityIdentifier CurrentUser { get; } =
        WindowsIdentity.GetCurrent().User ?? throw new InvalidOperationException("The current Windows user has no SID.");

    /// <summary>Creates a pipe ACL for the current user only.</summary>
    /// <returns>The pipe security.</returns>
    public static PipeSecurity ForPipe()
    {
        var security = new PipeSecurity();
        security.SetOwner(CurrentUser);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new PipeAccessRule(CurrentUser, PipeAccessRights.FullControl, AccessControlType.Allow));
        return security;
    }

    /// <summary>Creates a file ACL for the current user only, without inherited entries.</summary>
    /// <returns>The file security.</returns>
    public static FileSecurity ForFile()
    {
        var security = new FileSecurity();
        security.SetOwner(CurrentUser);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(CurrentUser, FileSystemRights.FullControl, AccessControlType.Allow));
        return security;
    }

    /// <summary>Creates a directory ACL for the current user only, inherited by children.</summary>
    /// <returns>The directory security.</returns>
    public static DirectorySecurity ForDirectory()
    {
        var security = new DirectorySecurity();
        security.SetOwner(CurrentUser);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(
            CurrentUser,
            FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow));
        return security;
    }
}
