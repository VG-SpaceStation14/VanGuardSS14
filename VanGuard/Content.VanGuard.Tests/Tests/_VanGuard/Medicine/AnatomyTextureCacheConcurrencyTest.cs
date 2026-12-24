#nullable enable
using System;
using System.Threading;
using Content.Client._VanGuard.Medicine.Anatomy;
using NUnit.Framework;

namespace Content.IntegrationTests.Tests._VanGuard.Medicine;

[TestFixture]
[TestOf(typeof(AnatomyTextures))]
[NonParallelizable]
public sealed class AnatomyTextureCacheConcurrencyTest
{
    [Test]
    public void ConcurrentLookupsDoNotCorruptCaches()
    {
        const int workerCount = 8;
        const int iterations = 2000;
        var run = Guid.NewGuid().ToString("N");
        using var start = new Barrier(workerCount);
        var errors = new Exception?[workerCount];
        var threads = new Thread[workerCount];

        for (var worker = 0; worker < workerCount; worker++)
        {
            var index = worker;
            threads[index] = new Thread(() =>
            {
                start.SignalAndWait();
                try
                {
                    for (var i = 0; i < iterations; i++)
                    {
                        AnatomyTextures.Get(AnatomyTextures.DollRsi, $"{run}_{index}_{i}");
                        AnatomyTextures.GetTexture($"/Textures/_VanGuard/Medical/Doll/{run}_{index}_{i}.png");
                    }
                }
                catch (Exception e)
                {
                    errors[index] = e;
                }
            });
            threads[index].Start();
        }

        foreach (var thread in threads)
            thread.Join();

        Assert.That(errors, Is.All.Null, "concurrent AnatomyTextures cache access must be thread-safe");
    }
}
