using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EcoCore.API;
using EcoCore.API.Events;
using EcoCore.Tests.TestHelpers;
using Xunit;

namespace EcoCore.Tests
{
    public class CalloutIntegrationTests
    {
        private static void CopyResource(string resourcesDirectory, string resourceName, Type resourceType)
        {
            string directory = Path.Combine(resourcesDirectory, resourceName);
            Directory.CreateDirectory(directory);
            string assemblyName = resourceType.Assembly.GetName().Name;
            File.Copy(resourceType.Assembly.Location, Path.Combine(directory, assemblyName + ".dll"));
        }

        [Fact]
        public void CalloutStartedEvent_DispatchInsertsCalloutHistory_AndPublishesDispatchRecordCreated()
        {
            using (TempDirectory temp = new TempDirectory())
            {
                string resourcesDir = Path.Combine(temp.Path, "Resources");
                CopyResource(resourcesDir, "Dispatch", typeof(EcoCore.Resources.Dispatch.DispatchResource));
                CopyResource(resourcesDir, "PatrolStats", typeof(EcoCore.Resources.PatrolStats.PatrolStatsResource));
                File.WriteAllText(Path.Combine(resourcesDir, "Dispatch", "config.json"), "{ \"enabled\": false }");
                File.WriteAllText(Path.Combine(resourcesDir, "PatrolStats", "config.json"), "{ \"recordNotifications\": true }");

                var records = new List<DispatchRecordCreatedEvent>();
                var notifications = new List<NotificationEvent>();

                using (EcoKernel kernel = new EcoKernel(new EcoKernelOptions { DataDirectory = temp.Path }))
                {
                    kernel.Events.Subscribe<DispatchRecordCreatedEvent>(delegate(DispatchRecordCreatedEvent e) { records.Add(e); });
                    kernel.Events.Subscribe<NotificationEvent>(delegate(NotificationEvent e) { notifications.Add(e); });

                    kernel.Start();
                    Assert.True(kernel.Resources.IsLoaded("Dispatch"));
                    Assert.True(kernel.Resources.IsLoaded("PatrolStats"));

                    // 1. CalloutStartedEvent -> Dispatch inserts into callout_history and publishes DispatchRecordCreatedEvent.
                    kernel.Events.Publish(new CalloutStartedEvent("Suspicious Vehicle", "SuspiciousVehicle", "LSPD", "Del Perro", "Prosperity Street") { Source = "EcoExampleCallout" });

                    Assert.Single(records);
                    DispatchRecordCreatedEvent record = records[0];
                    Assert.Equal("callout", record.RecordType);
                    Assert.Equal("active", record.Status);
                    Assert.Equal("Suspicious Vehicle", record.Title);
                    Assert.Equal("LSPD", record.Agency);
                    Assert.Equal("Del Perro", record.Zone);
                    Assert.Equal(string.Empty, record.Result);
                    Assert.Equal(0d, record.DurationSeconds);
                    Assert.True(record.RecordId > 0);
                    Assert.Equal("Dispatch", record.Source);

                    EcoRow history = kernel.Database.Query(
                        "SELECT * FROM callout_history WHERE id = @id",
                        EcoParams.From(new { id = record.RecordId })).Single();
                    Assert.Equal("Suspicious Vehicle", history.Get<string>("callout_name"));
                    Assert.Equal("SuspiciousVehicle", history.Get<string>("callout_type"));
                    Assert.Equal("LSPD", history.Get<string>("agency"));
                    Assert.Equal("Del Perro", history.Get<string>("zone"));
                    Assert.Equal("Prosperity Street", history.Get<string>("location"));
                    Assert.Equal("active", history.Get<string>("status"));
                    Assert.True(history.IsNull("completed_at_utc"));
                    Assert.True(history.IsNull("duration_ms"));
                    Assert.True(history.IsNull("result"));

                    Assert.Single(notifications);
                    Assert.Equal("Callout iniciado", notifications[0].Title);
                    Assert.Equal(NotificationLevel.Info, notifications[0].Level);
                    Assert.Contains("Suspicious Vehicle", notifications[0].Message);

                    // PatrolStats also consumes the new events.
                    EcoRow patrolCallout = kernel.Database.Query("SELECT * FROM patrol_callouts").Single();
                    Assert.Equal("Suspicious Vehicle", patrolCallout.Get<string>("callout_name"));
                    Assert.Equal("SuspiciousVehicle", patrolCallout.Get<string>("callout_type"));
                    Assert.Equal("LSPD", patrolCallout.Get<string>("agency"));
                    Assert.Equal("Del Perro", patrolCallout.Get<string>("zone"));
                    Assert.Equal("Prosperity Street", patrolCallout.Get<string>("location"));
                    Assert.Equal("active", patrolCallout.Get<string>("status"));

                    EcoRow patrolRecord = kernel.Database.Query("SELECT * FROM patrol_dispatch_records").Single();
                    Assert.Equal(record.RecordId, patrolRecord.Get<long>("record_id"));
                    Assert.Equal("callout", patrolRecord.Get<string>("record_type"));
                    Assert.Equal("active", patrolRecord.Get<string>("status"));
                    Assert.Equal("Suspicious Vehicle", patrolRecord.Get<string>("title"));
                    Assert.Equal(0L, patrolRecord.Get<long>("duration_ms"));

                    Assert.Equal(1L, kernel.Database.Scalar<long>("SELECT COUNT(*) FROM patrol_notifications WHERE level = 'Info' AND title = 'Callout iniciado'"));

                    // 2. CalloutCompletedEvent updates the same row with duration and result.
                    kernel.Events.Publish(new CalloutCompletedEvent("Suspicious Vehicle", "SuspiciousVehicle", "LSPD", "Del Perro", TimeSpan.FromSeconds(42.5), "Resolved") { Source = "EcoExampleCallout" });

                    Assert.Equal(2, records.Count);
                    DispatchRecordCreatedEvent completedRecord = records[1];
                    Assert.Equal(record.RecordId, completedRecord.RecordId);
                    Assert.Equal("callout", completedRecord.RecordType);
                    Assert.Equal("completed", completedRecord.Status);
                    Assert.Equal("Resolved", completedRecord.Result);
                    Assert.Equal(42.5, completedRecord.DurationSeconds, 3);
                    Assert.Equal("Dispatch", completedRecord.Source);

                    EcoRow updated = kernel.Database.Query(
                        "SELECT * FROM callout_history WHERE id = @id",
                        EcoParams.From(new { id = record.RecordId })).Single();
                    Assert.Equal("completed", updated.Get<string>("status"));
                    Assert.Equal(42500L, updated.Get<long>("duration_ms"));
                    Assert.Equal("Resolved", updated.Get<string>("result"));
                    Assert.False(updated.IsNull("completed_at_utc"));
                    Assert.Single(kernel.Database.Query("SELECT * FROM callout_history"));

                    EcoRow completedPatrolCallout = kernel.Database.Query("SELECT * FROM patrol_callouts").Single();
                    Assert.Equal("completed", completedPatrolCallout.Get<string>("status"));
                    Assert.Equal(42500L, completedPatrolCallout.Get<long>("duration_ms"));
                    Assert.Equal("Resolved", completedPatrolCallout.Get<string>("result"));
                    Assert.False(completedPatrolCallout.IsNull("completed_at_utc"));

                    EcoRow completedPatrolRecord = kernel.Database.Query("SELECT * FROM patrol_dispatch_records").Single();
                    Assert.Equal("completed", completedPatrolRecord.Get<string>("status"));
                    Assert.Equal(42500L, completedPatrolRecord.Get<long>("duration_ms"));
                    Assert.Equal("Resolved", completedPatrolRecord.Get<string>("result"));

                    Assert.Equal(2, notifications.Count);
                    Assert.Equal("Callout completado", notifications[1].Title);
                    Assert.Equal(NotificationLevel.Success, notifications[1].Level);
                    Assert.Equal(2L, kernel.Database.Scalar<long>("SELECT COUNT(*) FROM patrol_notifications"));

                    // 3. Completion without a previous start still records the callout.
                    kernel.Events.Publish(new CalloutCompletedEvent("Traffic Accident", "TrafficAccident", "BCSO", "Sandy Shores", TimeSpan.FromSeconds(10), "Handled by other unit") { Source = "Other" });

                    Assert.Equal(3, records.Count);
                    Assert.Equal("completed", records[2].Status);
                    Assert.Equal("Handled by other unit", records[2].Result);
                    Assert.Equal(2L, kernel.Database.Scalar<long>("SELECT COUNT(*) FROM callout_history"));

                    EcoRow orphan = kernel.Database.Query(
                        "SELECT * FROM callout_history WHERE id = @id",
                        EcoParams.From(new { id = records[2].RecordId })).Single();
                    Assert.Equal("Traffic Accident", orphan.Get<string>("callout_name"));
                    Assert.Equal("BCSO", orphan.Get<string>("agency"));
                    Assert.Equal("Sandy Shores", orphan.Get<string>("zone"));
                    Assert.Equal("completed", orphan.Get<string>("status"));
                    Assert.Equal(10000L, orphan.Get<long>("duration_ms"));

                    Assert.Equal(2L, kernel.Database.Scalar<long>("SELECT COUNT(*) FROM patrol_callouts"));
                    Assert.Equal(2L, kernel.Database.Scalar<long>("SELECT COUNT(*) FROM patrol_callouts WHERE status = 'completed'"));
                    Assert.Equal(2L, kernel.Database.Scalar<long>("SELECT COUNT(*) FROM patrol_dispatch_records"));
                    Assert.Equal(3L, kernel.Database.Scalar<long>("SELECT COUNT(*) FROM patrol_notifications"));
                }

                string dispatchLog = File.ReadAllText(Path.Combine(temp.Path, "logs", "Dispatch.log"));
                string patrolLog = File.ReadAllText(Path.Combine(temp.Path, "logs", "PatrolStats.log"));
                Assert.Contains("Callout #1 started: Suspicious Vehicle", dispatchLog);
                Assert.Contains("Callout #1 completed: Suspicious Vehicle (Resolved, 42500 ms)", dispatchLog);
                Assert.Contains("Recorded dispatch record #1 (callout, active)", patrolLog);
                Assert.Contains("Recorded callout started: Suspicious Vehicle", patrolLog);
                Assert.Contains("Recorded callout completed: Suspicious Vehicle", patrolLog);
            }
        }
    }
}
