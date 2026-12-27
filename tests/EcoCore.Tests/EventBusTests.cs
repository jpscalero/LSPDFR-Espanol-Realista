using System;
using System.Collections.Generic;
using EcoCore.API;
using EcoCore.Events;
using Xunit;

namespace EcoCore.Tests
{
    public class EventBusTests
    {
        [Fact]
        public void Publish_DeliversOnlyToSubscribersOfTheExactEventType()
        {
            using (EventBus bus = new EventBus())
            {
                int pings = 0;
                int others = 0;
                bus.Subscribe<TestPingEvent>(delegate { pings++; });
                bus.Subscribe<TestOtherEvent>(delegate { others++; });

                bus.Publish(new TestPingEvent("a"));

                Assert.Equal(1, pings);
                Assert.Equal(0, others);
            }
        }

        [Fact]
        public void Subscribe_HigherPriorityRunsFirst_ThenSubscriptionOrder()
        {
            using (EventBus bus = new EventBus())
            {
                var order = new List<string>();
                bus.Subscribe<TestPingEvent>(delegate { order.Add("low"); }, 0);
                bus.Subscribe<TestPingEvent>(delegate { order.Add("high-1"); }, 10);
                bus.Subscribe<TestPingEvent>(delegate { order.Add("high-2"); }, 10);
                bus.Subscribe<TestPingEvent>(delegate { order.Add("negative"); }, -5);

                bus.Publish(new TestPingEvent());

                Assert.Equal(new[] { "high-1", "high-2", "low", "negative" }, order.ToArray());
            }
        }

        [Fact]
        public void DisposeSubscription_RemovesHandler_AndIsIdempotent()
        {
            using (EventBus bus = new EventBus())
            {
                int calls = 0;
                IDisposable subscription = bus.Subscribe<TestPingEvent>(delegate { calls++; });
                Assert.Equal(1, bus.CountSubscribers<TestPingEvent>());

                subscription.Dispose();
                subscription.Dispose();
                bus.Publish(new TestPingEvent());

                Assert.Equal(0, calls);
                Assert.Equal(0, bus.CountSubscribers<TestPingEvent>());
            }
        }

        [Fact]
        public void HandlerException_DoesNotStopOtherHandlers_AndIsReported()
        {
            IEcoEvent reportedEvent = null;
            Exception reportedError = null;
            using (EventBus bus = new EventBus(delegate(IEcoEvent evt, Exception ex) { reportedEvent = evt; reportedError = ex; }))
            {
                var order = new List<string>();
                bus.Subscribe<TestPingEvent>(delegate { order.Add("first"); });
                bus.Subscribe<TestPingEvent>(delegate { throw new InvalidOperationException("boom"); });
                bus.Subscribe<TestPingEvent>(delegate { order.Add("third"); });

                bus.Publish(new TestPingEvent("x"));

                Assert.Equal(new[] { "first", "third" }, order.ToArray());
                Assert.NotNull(reportedEvent);
                Assert.IsType<TestPingEvent>(reportedEvent);
                Assert.IsType<InvalidOperationException>(reportedError);
            }
        }

        [Fact]
        public void Publish_InsideHandler_IsReentrant()
        {
            using (EventBus bus = new EventBus())
            {
                var order = new List<string>();
                bus.Subscribe<TestPingEvent>(delegate
                {
                    order.Add("ping");
                    bus.Publish(new TestOtherEvent("from-ping"));
                });
                bus.Subscribe<TestPingEvent>(delegate { order.Add("ping-2"); });
                bus.Subscribe<TestOtherEvent>(delegate(TestOtherEvent e) { order.Add("other:" + e.Payload); });

                bus.Publish(new TestPingEvent());

                Assert.Equal(new[] { "ping", "other:from-ping", "ping-2" }, order.ToArray());
            }
        }

        [Fact]
        public void NullArguments_Throw()
        {
            using (EventBus bus = new EventBus())
            {
                Assert.Throws<ArgumentNullException>(() => bus.Publish<TestPingEvent>(null));
                Assert.Throws<ArgumentNullException>(() => bus.Subscribe<TestPingEvent>(null));
                Assert.Throws<ArgumentNullException>(() => bus.Subscribe<TestPingEvent>(null, 1));
            }
        }

        [Fact]
        public void DisposeBus_ClearsSubscribers_AndPublishBecomesNoOp()
        {
            EventBus bus = new EventBus();
            int calls = 0;
            bus.Subscribe<TestPingEvent>(delegate { calls++; });

            bus.Dispose();
            bus.Publish(new TestPingEvent());

            Assert.Equal(0, calls);
            Assert.Equal(0, bus.CountSubscribers<TestPingEvent>());
            Assert.Throws<ObjectDisposedException>(() => bus.Subscribe<TestPingEvent>(delegate { }));
        }
    }
}
