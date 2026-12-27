using System;

namespace EcoCore.API
{
    /// <summary>Queues work to run on the game main thread (RAGE/LSPDFR thread).</summary>
    public interface IEcoMainThreadDispatcher
    {
        void Post(Action action);
    }

    /// <summary>
    /// Entry point for background threads (HTTP, timers) that must publish events or touch game
    /// state. When the host installs a dispatcher, actions run later on the main thread. When no
    /// dispatcher is installed (unit tests, tools), actions run inline.
    /// </summary>
    public static class EcoMainThread
    {
        private static readonly object Sync = new object();
        private static IEcoMainThreadDispatcher _dispatcher;
        private static bool _isMainThread;

        /// <summary>Installs the host dispatcher so background posts are queued to the game thread.</summary>
        public static void Install(IEcoMainThreadDispatcher dispatcher)
        {
            if (dispatcher == null) throw new ArgumentNullException("dispatcher");
            lock (Sync) { _dispatcher = dispatcher; }
        }

        /// <summary>Removes the dispatcher if it is the installed one.</summary>
        public static void Uninstall(IEcoMainThreadDispatcher dispatcher)
        {
            lock (Sync)
            {
                if (ReferenceEquals(_dispatcher, dispatcher)) _dispatcher = null;
            }
        }

        /// <summary>True while the host runs actions on its main thread drain loop.</summary>
        public static bool IsMainThread
        {
            get { lock (Sync) { return _isMainThread; } }
        }

        public static bool IsInstalled
        {
            get { lock (Sync) { return _dispatcher != null; } }
        }

        /// <summary>Posts an action to the main thread, or runs it inline when no dispatcher is installed.</summary>
        public static void Post(Action action)
        {
            if (action == null) return;
            IEcoMainThreadDispatcher dispatcher;
            lock (Sync) { dispatcher = _dispatcher; }
            if (dispatcher == null) { action(); return; }
            dispatcher.Post(action);
        }

        /// <summary>Marks the calling thread as the main thread while it drains posted actions.</summary>
        public static void SetMainThread(bool value)
        {
            lock (Sync) { _isMainThread = value; }
        }
    }
}
