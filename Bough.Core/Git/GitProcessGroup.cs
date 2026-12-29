using Microsoft.Win32.SafeHandles;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Bough.Core.Git
{
    // Keeps a running Git command together with the programs that it starts, so that all of them stop at the same moment.
    // When Windows stops them one after another, a program that is just starting fails and opens an error window (0xc0000142).
    public class GitProcessGroup : IDisposable
    {
        private const int _accountingInformation = 1;
        private const uint _stoppedExitCode = uint.MaxValue;
        private const int _emptyCheckMilliseconds = 10;
        private const int _emptyTimeoutMilliseconds = 5000;
        private readonly Process _process;
        private readonly SafeWaitHandle _job;

        // Create the group right after the start. Git needs some time to load before it can start another program.
        public GitProcessGroup(Process process)
        {
            _process = process;
            if (OperatingSystem.IsWindows() == false)
            {
                return;
            }

            SafeWaitHandle job = CreateJobObjectW(IntPtr.Zero, null);
            if (job.IsInvalid == true)
            {
                job.Dispose();
                return;
            }
            if (AssignProcessToJobObject(job, process.SafeHandle) == false)
            {
                job.Dispose();
                return;
            }
            _job = job;
        }

        public async Task StopAsync()
        {
            if (_job != null)
            {
                if (TerminateJobObject(_job, _stoppedExitCode) == true)
                {
                    await WaitUntilEmptyAsync();
                }
            }

            // Covers the other systems, a group that Windows refused and a program that started before Git joined the group.
            try
            {
                _process.Kill(true);
            }
            catch (InvalidOperationException)
            {
            }
            await _process.WaitForExitAsync(CancellationToken.None);
        }

        // Closing the group does not stop anything. Git can leave a program running on purpose after a normal end.
        public void Dispose()
        {
            _job?.Dispose();
        }

        private async Task WaitUntilEmptyAsync()
        {
            long startedAt = Environment.TickCount64;
            while (Environment.TickCount64 - startedAt < _emptyTimeoutMilliseconds)
            {
                if (QueryInformationJobObject(_job, _accountingInformation, out JobAccounting accounting, Marshal.SizeOf<JobAccounting>(), IntPtr.Zero) == false)
                {
                    return;
                }
                if (accounting.ActiveProcesses == 0)
                {
                    return;
                }
                await Task.Delay(_emptyCheckMilliseconds);
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern SafeWaitHandle CreateJobObjectW(IntPtr securityAttributes, string name);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern bool AssignProcessToJobObject(SafeWaitHandle job, SafeProcessHandle process);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern bool TerminateJobObject(SafeWaitHandle job, uint exitCode);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern bool QueryInformationJobObject(SafeWaitHandle job, int informationClass, out JobAccounting information, int size, IntPtr returnedSize);

        // The layout of JOBOBJECT_BASIC_ACCOUNTING_INFORMATION.
        [StructLayout(LayoutKind.Sequential)]
        private struct JobAccounting
        {
            public long TotalUserTime;
            public long TotalKernelTime;
            public long ThisPeriodTotalUserTime;
            public long ThisPeriodTotalKernelTime;
            public uint TotalPageFaultCount;
            public uint TotalProcesses;
            public uint ActiveProcesses;
            public uint TotalTerminatedProcesses;
        }
    }
}
