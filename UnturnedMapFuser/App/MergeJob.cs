using Serilog;
using Serilog.Core;
using Serilog.Events;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnturnedMapFuser.Services;

namespace UnturnedMapFuser.App
{
    /// <summary>Runs one merge at a time in the background and keeps its log for the page</summary>
    public class MergeJob : ILogEventSink
    {
        public record LogLine(string Level, string Text);
        public record Status(string State, List<LogLine> Log);

        private readonly object lockObject = new();
        private readonly List<LogLine> log = new();
        private string state = "idle";

        // The sink is shared by the whole app, but only the thread of the merge belongs to the job
        private readonly AsyncLocal<bool> isMerging = new();

        public Status GetStatus()
        {
            lock (lockObject)
            {
                return new Status(state, log.ToList());
            }
        }

        /// <summary>Returns false if another merge is still running</summary>
        public bool TryStart(Config config)
        {
            lock (lockObject)
            {
                if (state == "running")
                {
                    return false;
                }

                state = "running";
                log.Clear();
            }

            Task.Run(() =>
            {
                isMerging.Value = true;
                string result = "failed";
                try
                {
                    MapMerger.Merge(config, "backups");
                    Log.Information($"Merged {config.Maps.Count} maps into {config.OutputMap.Path}");
                    result = "done";
                }
                catch (Exception e)
                {
                    Log.Error(e, $"The merge failed: {e.Message}");
                }

                lock (lockObject)
                {
                    state = result;
                }
            });

            return true;
        }

        public void Emit(LogEvent logEvent)
        {
            if (!isMerging.Value)
            {
                return;
            }

            string level = logEvent.Level switch
            {
                LogEventLevel.Warning => "warning",
                LogEventLevel.Error or LogEventLevel.Fatal => "error",
                _ => "info"
            };

            lock (lockObject)
            {
                log.Add(new LogLine(level, logEvent.RenderMessage()));
            }
        }
    }
}
