using System;
using System.Diagnostics;
using System.Threading;
using MicSwitch.Services;
using NUnit.Framework;
using PoeShared.Logging;
using PoeShared.Scaffolding;
using Shouldly;

namespace MicSwitch.Tests.Services
{
    /// <summary>
    ///     Tests for <see cref="SingleInstanceGate"/> - the mutex acquisition policy behind the
    ///     "Application is already running !" gate: a genuine second launch fails fast, a restart
    ///     (the <see cref="SingleInstanceGate.RestartMarker"/> in the command line) waits for the
    ///     predecessor to release instead of rejecting the brief overlap. Real named mutexes and
    ///     holder threads are used - the gate's whole contract is about cross-thread/cross-process
    ///     ownership, which a fake cannot express.
    /// </summary>
    [TestFixture]
    public class SingleInstanceGateFixture
    {
        private static int nameCounter;

        private IFluentLog log;

        [SetUp]
        public void SetUp()
        {
            log = typeof(SingleInstanceGateFixture).PrepareLogger();
        }

        private static string UniqueMutexName() =>
            $"MicSwitch.Tests.{Guid.NewGuid():N}.{Interlocked.Increment(ref nameCounter)}";

        [Test]
        public void ShouldDetectRestartMarkerInCommandLine()
        {
            // the exe path is skipped, the marker is matched case-insensitively
            SingleInstanceGate.IsRestartRequested(new[] { "MicSwitch.exe", SingleInstanceGate.RestartMarker }).ShouldBeTrue();
            SingleInstanceGate.IsRestartRequested(new[] { "MicSwitch.exe", "--RESTARTING" }).ShouldBeTrue();
            SingleInstanceGate.IsRestartRequested(new[] { "MicSwitch.exe", "--profile", "test" }).ShouldBeFalse();
            SingleInstanceGate.IsRestartRequested(new[] { "MicSwitch.exe" }).ShouldBeFalse();
        }

        [Test]
        public void ShouldAcquireImmediatelyWhenMutexIsFree()
        {
            using var mutex = new Mutex(false, UniqueMutexName());

            SingleInstanceGate.Acquire(mutex, isRestart: false, log).ShouldBeTrue();

            mutex.ReleaseMutex();
        }

        [Test]
        public void ShouldRejectSecondLaunchWithoutWaiting()
        {
            var name = UniqueMutexName();
            using var predecessor = new MutexHolder(name, holdFor: TimeSpan.FromMilliseconds(300));
            predecessor.Held.Wait(TimeSpan.FromSeconds(5)).ShouldBeTrue();

            using var mutex = new Mutex(false, name);
            var stopwatch = Stopwatch.StartNew();

            // a genuine second launch must fail fast (zero wait), not block on the holder
            SingleInstanceGate.Acquire(mutex, isRestart: false, log).ShouldBeFalse();

            stopwatch.ElapsedMilliseconds.ShouldBeLessThan(250);
            predecessor.Join();
        }

        [Test]
        public void ShouldWaitForPredecessorDuringRestart()
        {
            var name = UniqueMutexName();
            using var predecessor = new MutexHolder(name, holdFor: TimeSpan.FromMilliseconds(500));
            predecessor.Held.Wait(TimeSpan.FromSeconds(5)).ShouldBeTrue();

            using var mutex = new Mutex(false, name);

            // the restart path waits for the predecessor instead of rejecting the overlap
            SingleInstanceGate.Acquire(
                mutex,
                isRestart: true,
                log,
                waitTimeout: TimeSpan.FromSeconds(5),
                pollInterval: TimeSpan.FromMilliseconds(50)).ShouldBeTrue();

            mutex.ReleaseMutex();
            predecessor.Join();
        }

        [Test]
        public void ShouldRejectRestartWhenPredecessorNeverReleases()
        {
            var name = UniqueMutexName();
            using var predecessor = new MutexHolder(name, holdFor: Timeout.InfiniteTimeSpan);
            predecessor.Held.Wait(TimeSpan.FromSeconds(5)).ShouldBeTrue();

            try
            {
                using var mutex = new Mutex(false, name);

                SingleInstanceGate.Acquire(
                    mutex,
                    isRestart: true,
                    log,
                    waitTimeout: TimeSpan.FromMilliseconds(300),
                    pollInterval: TimeSpan.FromMilliseconds(50)).ShouldBeFalse();
            }
            finally
            {
                predecessor.Release();
                predecessor.Join();
            }
        }

        [Test]
        public void ShouldAcquireAbandonedMutexAndReportIt()
        {
            // a predecessor that dies while holding the mutex: the next acquirer is granted
            // ownership through an AbandonedMutexException, which App catches and continues from
            var name = UniqueMutexName();
            using var predecessor = new MutexHolder(name, holdFor: Timeout.InfiniteTimeSpan);
            predecessor.Held.Wait(TimeSpan.FromSeconds(5)).ShouldBeTrue();

            using (var mutex = new Mutex(false, name))
            {
                // end the holder without letting it release: the mutex becomes abandoned
                predecessor.TerminateWithoutReleasing();
                predecessor.Join();

                Assert.Throws<AbandonedMutexException>(
                    () => SingleInstanceGate.Acquire(mutex, isRestart: false, log));

                // ownership was granted despite the abandonment: release to clean up
                mutex.ReleaseMutex();
            }
        }

        /// <summary>
        ///     Holds a named mutex on a background thread until released (or terminated without
        ///     releasing, to simulate a crashed predecessor abandoning the mutex).
        /// </summary>
        private sealed class MutexHolder : IDisposable
        {
            private readonly ManualResetEventSlim held = new(false);
            private readonly ManualResetEventSlim releaseSignal = new(false);
            private readonly Thread thread;
            private volatile bool terminateWithoutReleasing;

            public MutexHolder(string name, TimeSpan holdFor)
            {
                thread = new Thread(() =>
                {
                    using var mutex = new Mutex(false, name);
                    mutex.WaitOne();
                    held.Set();
                    if (holdFor == Timeout.InfiniteTimeSpan)
                    {
                        releaseSignal.Wait();
                    }
                    else
                    {
                        Thread.Sleep(holdFor);
                    }

                    if (terminateWithoutReleasing)
                    {
                        // exit while owning the mutex: it becomes abandoned for the next acquirer
                        return;
                    }

                    try
                    {
                        mutex.ReleaseMutex();
                    }
                    catch (ApplicationException)
                    {
                        // someone else took ownership in the meantime
                    }
                })
                {
                    IsBackground = true
                };
                thread.Start();
            }

            public ManualResetEventSlim Held => held;

            public void Release() => releaseSignal.Set();

            /// <summary>Ends the holder thread while it still owns the mutex</summary>
            public void TerminateWithoutReleasing()
            {
                terminateWithoutReleasing = true;
                releaseSignal.Set();
            }

            public void Join() => thread.Join(TimeSpan.FromSeconds(5));

            public void Dispose()
            {
                releaseSignal.Dispose();
                held.Dispose();
            }
        }
    }
}