using CView.Infrastructure.Caching;
using CView.Infrastructure.Music;
using CView.Infrastructure.Messaging;
using CodeWF.Toolkit.EventBus;

using Xunit;

namespace CView.Infrastructure.Tests;

/// <summary>
/// 进程内缓存(Microsoft.Extensions.Caching.Memory 门面)与事件总线(CodeWF.Toolkit.EventBus):
/// 值往返、超容量收缩、发布订阅回路。均纯托管无反射,AOT/跨平台安全。
/// </summary>
public sealed class MemoryStoreAndBusTests
{
    [Fact]
    public void MemoryStore_RoundTrip()
    {
        var store = new MemoryStore(8);

        store.Set("a", "alpha");
        store.Set("b", new byte[] { 1, 2, 3 });

        Assert.Equal("alpha", store.Get<string>("a"));
        Assert.Equal([1, 2, 3], store.Get<byte[]>("b"));
        Assert.Null(store.Get<string>("missing"));
    }

    [Fact]
    public void MemoryStore_CapacityTrims()
    {
        var store = new MemoryStore(2);

        store.Set("k1", "v1");
        store.Set("k2", "v2");
        store.Set("k3", "v3");

        var remaining = new[] { "k1", "k2", "k3" }.Count(k => store.Get<string>(k) is not null);
        Assert.True(remaining <= 2, $"超容量应即时收缩(实际剩 {remaining} 条)");
    }

    [Fact]
    public void EventBus_PublishSubscribeRoundTrip()
    {
        // 独立总线实例,不污染共享单例的既有订阅。
        IEventBus bus = new EventBus();
        NowPlayingChangedEvent? received = null;
        bus.Subscribe<NowPlayingChangedEvent>(e => received = e);

        bus.Publish(new NowPlayingChangedEvent("夜车", "林晚", "local"));

        Assert.NotNull(received);
        Assert.Equal("夜车", received!.Title);
        Assert.Equal("林晚", received.Artist);
        Assert.Equal("local", received.Kind);
    }

    [Fact]
    public void EventBus_SharedInstanceRoundTrip()
    {
        NowPlayingChangedEvent? received = null;
        void Handler(NowPlayingChangedEvent e) => received = e;
        InProcessEventBus.Instance.Subscribe<NowPlayingChangedEvent>(Handler);
        try
        {
            InProcessEventBus.Instance.Publish(new NowPlayingChangedEvent("海边的散步", null, "online"));
            Assert.NotNull(received);
            Assert.Equal("海边的散步", received!.Title);
            Assert.Null(received.Artist);
        }
        finally
        {
            InProcessEventBus.Instance.Unsubscribe<NowPlayingChangedEvent>(Handler);
        }
    }
}
