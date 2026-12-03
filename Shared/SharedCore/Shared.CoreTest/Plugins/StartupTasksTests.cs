using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Plugins;

namespace Shared.CoreTest.Plugins
{
    public class StartupTasksTests
    {
        static readonly List<string> s_ran = [];

        class FirstTask : IStartupTask { public void Run() => s_ran.Add("first"); }
        class SecondTask : IStartupTask { public void Run() => s_ran.Add("second"); }
        class ThrowingTask : IStartupTask { public void Run() => throw new InvalidOperationException("run failed"); }
        class UnbuildableTask : IStartupTask
        {
            public UnbuildableTask() => throw new InvalidOperationException("constructor failed");
            public void Run() => s_ran.Add("unbuildable");
        }

        [SetUp]
        public void Setup() => s_ran.Clear();

        static IServiceProvider Build(Action<IPluginRegistrar> register)
        {
            var services = new ServiceCollection();
            register(new PluginRegistrar(services, "test"));
            return services.BuildServiceProvider();
        }

        [Test]
        public void Tasks_run_once_each_in_registration_order()
        {
            var provider = Build(r =>
            {
                r.AddStartupTask<SecondTask>();
                r.AddStartupTask<FirstTask>();
            });

            var failed = StartupTasks.RunAll(provider);

            Assert.That(s_ran, Is.EqualTo(new[] { "second", "first" }));
            Assert.That(failed, Is.Empty);
        }

        [Test]
        public void A_task_that_throws_while_running_or_being_built_does_not_stop_the_others()
        {
            var provider = Build(r =>
            {
                r.AddStartupTask<ThrowingTask>();
                r.AddStartupTask<FirstTask>();
                r.AddStartupTask<UnbuildableTask>();
                r.AddStartupTask<SecondTask>();
            });

            var failed = StartupTasks.RunAll(provider);

            Assert.That(s_ran, Is.EqualTo(new[] { "first", "second" }));
            Assert.That(failed, Is.EqualTo(new[] { typeof(ThrowingTask), typeof(UnbuildableTask) }));
        }

        [Test]
        public void No_registered_tasks_is_fine()
        {
            Assert.That(StartupTasks.RunAll(Build(_ => { })), Is.Empty);
        }
    }
}
