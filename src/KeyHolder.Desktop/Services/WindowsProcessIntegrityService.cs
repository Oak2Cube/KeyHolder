using KeyHolder.Desktop.Services.Native;

namespace KeyHolder.Desktop.Services;

/// <summary>Reads the mandatory integrity level of a process token with limited query rights.</summary>
internal sealed unsafe class WindowsProcessIntegrityService : IProcessIntegrityService
{
    public int? GetIntegrityLevel(int processId)
    {
        if (processId <= 0)
        {
            return null;
        }

        var process = NativeMethods.OpenProcess(NativeMethods.ProcessQueryLimitedInformation, inherit: false, (uint)processId);
        if (process == 0)
        {
            return null;
        }

        nint token = 0;
        try
        {
            if (!NativeMethods.OpenProcessToken(process, NativeMethods.TokenQuery, out token))
            {
                return null;
            }

            _ = NativeMethods.GetTokenInformation(token, NativeMethods.TokenIntegrityLevel, null, 0, out var needed);
            if (needed == 0 || needed > 1024)
            {
                return null;
            }

            var buffer = stackalloc byte[(int)needed];
            if (!NativeMethods.GetTokenInformation(token, NativeMethods.TokenIntegrityLevel, buffer, needed, out _))
            {
                return null;
            }

            // TOKEN_MANDATORY_LABEL starts with the SID pointer.
            var sid = *(nint*)buffer;
            if (sid == 0)
            {
                return null;
            }

            var count = *NativeMethods.GetSidSubAuthorityCount(sid);
            if (count == 0)
            {
                return null;
            }

            return (int)*NativeMethods.GetSidSubAuthority(sid, (uint)(count - 1));
        }
        finally
        {
            if (token != 0)
            {
                _ = NativeMethods.CloseHandle(token);
            }

            _ = NativeMethods.CloseHandle(process);
        }
    }
}