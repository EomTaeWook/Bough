using Dignus.Log;
using Microsoft.Win32.SafeHandles;
using System;
using System.Collections.Generic;
using System.ComponentModel;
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
        private const uint _processListSnapshot = 2;
        // Terminate, set quota and query limited information. A process needs these rights to join a group.
        private const uint _groupAccess = 0x1101;
        private const uint _stoppedExitCode = uint.MaxValue;
        private const int _emptyCheckMilliseconds = 10;
        private const int _emptyTimeoutMilliseconds = 5000;
        private const string _consoleHostName = "conhost.exe";
        private readonly Process _process;
        private readonly SafeWaitHandle _job;

        // Create the group right after the start of the process.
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

        // Also stops the programs that are left when Git itself has already ended.
        public async Task StopAsync()
        {
            if (_job == null)
            {
                if (_process.HasExited == false)
                {
                    await StopTreeAsync();
                }
                return;
            }

            AddEarlyPrograms();
            if (await StopGroupAsync() == false)
            {
                await StopTreeAsync();
                return;
            }
            await _process.WaitForExitAsync(CancellationToken.None);
        }

        // Closing the group does not stop anything. Git can leave a program running on purpose after a normal end.
        public void Dispose()
        {
            _job?.Dispose();
        }

        // Returns false when Windows did not confirm that every program of the group has ended.
        private async Task<bool> StopGroupAsync()
        {
            if (TerminateJobObject(_job, _stoppedExitCode) == false)
            {
                LogHelper.Error($"Git process group could not be stopped. error:{Marshal.GetLastWin32Error()}.");
                return false;
            }
            return await WaitUntilEmptyAsync();
        }

        private async Task StopTreeAsync()
        {
            try
            {
                _process.Kill(true);
            }
            catch (InvalidOperationException)
            {
            }
            catch (Exception exception) when (exception is Win32Exception || exception is AggregateException)
            {
                // The caller still reports why Git was stopped, not this failure.
                LogHelper.Error($"Git process tree could not be stopped completely. reason:{exception.GetType().Name}.");
                return;
            }
            await _process.WaitForExitAsync(CancellationToken.None);
        }

        private async Task<bool> WaitUntilEmptyAsync()
        {
            long startedAt = Environment.TickCount64;
            while (Environment.TickCount64 - startedAt < _emptyTimeoutMilliseconds)
            {
                if (QueryInformationJobObject(_job, _accountingInformation, out JobAccounting accounting, Marshal.SizeOf<JobAccounting>(), IntPtr.Zero) == false)
                {
                    LogHelper.Error($"Git process group state could not be read. error:{Marshal.GetLastWin32Error()}.");
                    return false;
                }
                if (accounting.ActiveProcesses == 0)
                {
                    return true;
                }
                await Task.Delay(_emptyCheckMilliseconds);
            }
            LogHelper.Error($"Git process group is not confirmed to have ended. limit:{_emptyTimeoutMilliseconds}ms.");
            return false;
        }

        // A program that Git starts joins by itself, except one that Git started before it joined the group. That one is added here.
        // It can start another program before it is added, so the search ends only when it finds nothing new.
        private void AddEarlyPrograms()
        {
            if (GetProcessTimes(_process.SafeHandle, out long gitStartedAt, out _, out _, out _) == false)
            {
                return;
            }

            HashSet<uint> members = new() { (uint)_process.Id };
            bool added = true;
            while (added == true)
            {
                added = AddProgramsOf(members, gitStartedAt);
            }
        }

        private bool AddProgramsOf(HashSet<uint> members, long gitStartedAt)
        {
            bool added = false;
            using SafeFileHandle snapshot = CreateToolhelp32Snapshot(_processListSnapshot, 0);
            if (snapshot.IsInvalid == true)
            {
                return false;
            }

            ProcessEntry entry = new() { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
            bool hasEntry = Process32FirstW(snapshot, ref entry);
            while (hasEntry == true)
            {
                if (IsNewProgram(entry, members) == true)
                {
                    if (TryAddProgram(entry, gitStartedAt) == true)
                    {
                        members.Add(entry.ProcessId);
                        added = true;
                    }
                }
                hasEntry = Process32NextW(snapshot, ref entry);
            }
            return added;
        }

        private static bool IsNewProgram(ProcessEntry entry, HashSet<uint> members)
        {
            if (members.Contains(entry.ProcessId) == true)
            {
                return false;
            }
            return members.Contains(entry.ParentProcessId);
        }

        private bool TryAddProgram(ProcessEntry entry, long gitStartedAt)
        {
            // The console host ends by itself after the last program that uses it. A program that loses it early fails to start.
            if (entry.FileName == _consoleHostName)
            {
                return false;
            }

            using SafeProcessHandle program = OpenProcess(_groupAccess, false, entry.ProcessId);
            if (program.IsInvalid == true)
            {
                return false;
            }
            if (GetProcessTimes(program, out long startedAt, out _, out _, out _) == false)
            {
                return false;
            }
            // Windows reuses process numbers. An older program only names a parent that had the same number before.
            if (startedAt < gitStartedAt)
            {
                return false;
            }
            return AssignProcessToJobObject(_job, program);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern SafeWaitHandle CreateJobObjectW(IntPtr securityAttributes, string name);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern bool AssignProcessToJobObject(SafeWaitHandle job, SafeProcessHandle process);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool TerminateJobObject(SafeWaitHandle job, uint exitCode);

        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool QueryInformationJobObject(SafeWaitHandle job, int informationClass, out JobAccounting information, int size, IntPtr returnedSize);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint processId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool Process32FirstW(SafeFileHandle snapshot, ref ProcessEntry entry);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool Process32NextW(SafeFileHandle snapshot, ref ProcessEntry entry);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern SafeProcessHandle OpenProcess(uint access, bool inheritHandle, uint processId);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern bool GetProcessTimes(SafeProcessHandle process, out long startedAt, out long endedAt, out long kernelTime, out long userTime);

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

        // The layout of PROCESSENTRY32W.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ProcessEntry
        {
            public uint Size;
            public uint UsageCount;
            public uint ProcessId;
            public UIntPtr DefaultHeapId;
            public uint ModuleId;
            public uint ThreadCount;
            public uint ParentProcessId;
            public int BasePriority;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string FileName;
        }
    }
}
