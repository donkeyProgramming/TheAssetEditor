using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Core;
using Editors.KitbasherEditor.Core.MenuBarViews;
using Editors.KitbasherEditor.Interactions;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Gizmo;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Navigation;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.Rendering.RenderItems;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.WpfWindow;
using GameWorld.Core.WpfWindow.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Moq;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Shared.Core.Commands;
using Shared.Core.ErrorHandling;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Test.TestingUtility.Shared;
using Keyboard = System.Windows.Input.Keyboard;

namespace E2EVerification
{
    [Apartment(ApartmentState.STA)]
    public sealed class KitbashInteractionTests
    {
        private AssetEditorTestRunner _runner = null!;
        private Logger _logger = null!;
        private TestLog _log = null!;
        private Config _main = null!;
        private Config _second = null!;
        private Config _third = null!;

        [SetUp]
        public void SetUp()
        {
            _main = new Config("first", true);
            _second = new Config("second", false);
            _third = new Config("third", false);
            _log = new TestLog();
            _logger = new LoggerConfiguration().WriteTo.Sink(_log).CreateLogger();
            _runner = new AssetEditorTestRunner([new KitbasherPlugin(), new InteractionPlugin([_main, _second, _third])],
                configureServices: services =>
                {
                    services.RemoveAll<IScopedLogger>();
                    services.AddSingleton<IScopedLogger>(new TestLogger(_logger));
                    services.RemoveAll<IKeyboardComponent>();
                    services.AddScoped<IKeyboardComponent, KeyboardComponent>();
                    services.RemoveAll<IMouseComponent>();
                    services.AddScoped<IMouseComponent, MouseComponent>();
                    services.RemoveAll<IWpfGame>();
                    services.AddScoped<IWpfGame>(_ => new WpfGameMock(new Border { Focusable = true, Height = 60 }));
                });
            _runner.CreateCaContainer();
        }

        [TearDown]
        public void TearDown()
        {
            _runner.Dispose();
            _logger.Dispose();
        }

        [Test]
        public void ConflictLogsEveryProviderOnceForEachCombinationAndTab()
        {
            var editor = (KitbasherViewModel)Open();
            var first = Get<KitbashInteractionHost>(editor);
            var mouse = (MouseComponent)Get<IMouseComponent>(editor);
            Assert.That(mouse.HasModelInput, Is.True);
            Assert.That(first.ViewportWidget, Is.TypeOf<Border>());
            Assert.That(editor.ViewportWidget, Is.SameAs(first.ViewportWidget));
            _second.Enabled = true;
            _third.Enabled = true;
            first.Update(new GameTime());
            first.Update(new GameTime());

            var second = Get<KitbashInteractionHost>(Open());
            Assert.Multiple(() =>
            {
                Assert.That(first.IsInteractionActive, Is.False);
                Assert.That(first.ViewportWidget, Is.Null);
                Assert.That(editor.ViewportWidget, Is.Null);
                Assert.That(mouse.HasModelInput, Is.False);
                Assert.That(second.IsInteractionActive, Is.False);
                Assert.That(_log.Events, Has.Count.EqualTo(2));
                Assert.That(_log.Events.Select(entry => entry.Level), Is.All.EqualTo(LogEventLevel.Warning));
                Assert.That(_log.Events.Select(entry => entry.RenderMessage()), Is.All.Contains("first, second, third"));
                Assert.That(_log.Events.Select(entry => entry.RenderMessage()), Is.All.Contains(KitbasherPlugin.KitbashEditor.Value));
            });

            _third.Enabled = false;
            first.Update(new GameTime());
            Assert.That(_log.Events, Has.Count.EqualTo(3));
            _third.Enabled = true;
            first.Update(new GameTime());
            Assert.That(_log.Events, Has.Count.EqualTo(3));

            _second.Enabled = false;
            _third.Enabled = false;
            first.Update(new GameTime());
            Assert.That(first.IsInteractionActive, Is.True);
        }

        [TestCase("constructor")]
        [TestCase(nameof(IKitbashInteractionProvider.Id))]
        [TestCase(nameof(IKitbashInteractionProvider.IsEnabled))]
        [TestCase(nameof(IKitbashInteractionProvider.Create))]
        [TestCase(nameof(IKitbashInteraction.CreateViewportWidget))]
        [TestCase(nameof(IKitbashInteraction.TryHandleInput))]
        [TestCase(nameof(IKitbashInteraction.TryBeginHandleDrag))]
        [TestCase(nameof(IKitbashInteraction.Update))]
        [TestCase(nameof(IKitbashInteraction.BuildOverlay))]
        [TestCase(nameof(IKitbashInteraction.OnInterrupted))]
        [TestCase(nameof(IDisposable.Dispose))]
        public void FailureIsQuarantinedInOnlyTheAffectedViewport(string operation)
        {
            _main.Failure = operation;
            var first = Get<KitbashInteractionHost>(Open());
            switch (operation)
            {
                case nameof(IKitbashInteraction.TryHandleInput):
                    first.OnKey(new ViewportKeyTransition(Keys.R, true, ViewportModifiers.None), Vector2.Zero);
                    break;
                case nameof(IKitbashInteraction.TryBeginHandleDrag):
                    first.HandleDrag(new KitbashHandleHit(GizmoAxis.X, GizmoMode.Rotate, Vector3.Zero, Vector2.Zero, ViewportModifiers.None));
                    break;
                case nameof(IKitbashInteraction.OnInterrupted):
                    first.Interrupt(KitbashInterruption.FocusLost);
                    break;
                case nameof(IDisposable.Dispose):
                    _main.Enabled = false;
                    first.Update(new GameTime());
                    _main.Enabled = true;
                    break;
                default:
                    first.Update(new GameTime());
                    break;
            }

            _main.Failure = null;
            first.Update(new GameTime());
            var other = Get<KitbashInteractionHost>(Open());
            Assert.Multiple(() =>
            {
                Assert.That(first.IsInteractionActive, Is.False);
                Assert.That(first.ViewportWidget, Is.Null);
                Assert.That(other.IsInteractionActive, Is.True);
                Assert.That(other.ViewportWidget, Is.TypeOf<Border>());
                Assert.That(_log.Events, Has.Count.EqualTo(1));
                Assert.That(_log.Events[0].Level, Is.EqualTo(LogEventLevel.Error));
                Assert.That(_log.Events[0].RenderMessage(), Does.Contain(operation).And.Contain("first").And.Contain(KitbasherPlugin.KitbashEditor.Value));
            });
        }

        [TestCase(KitbashInterruption.FocusLost)]
        [TestCase(KitbashInterruption.CaptureLost)]
        [TestCase(KitbashInterruption.ViewportHidden)]
        [TestCase(KitbashInterruption.Faulted)]
        public void InterruptionRestoresUncommittedGeometry(KitbashInterruption reason)
        {
            var editor = Open();
            var host = Get<KitbashInteractionHost>(editor);
            var instance = _main.Contexts.Single();
            var parent = Get<SceneManager>(editor).RootNode;
            var geometry = new MeshObject(Mock.Of<IGraphicsCardGeometry>(), "")
            {
                VertexArray =
                [
                    new() { Position = new Vector4(0, 0, 0, 1) },
                    new() { Position = new Vector4(1, 0, 0, 1) },
                    new() { Position = new Vector4(0, 1, 0, 1) },
                ],
                IndexArray = [0, 1, 2],
            };
            var mesh = parent.AddObject(new Rmv2MeshNode(geometry, new WeightedMaterial(), null!, null!));
            Get<SelectionManager>(editor).GetState<ObjectSelectionState>().ModifySelection([mesh], onlyRemove: false);

            Assert.That(instance.TryBeginTransform(new KitbashTransformRequest(Vector3.Zero), out var session), Is.True);
            using (session)
            {
                Assert.That(session!.TryReplacePreview(KitbashTransformDelta.Identity with { Translation = Vector3.UnitX }), Is.True);
                Assert.That(geometry.GetVertexById(0), Is.EqualTo(Vector3.UnitX));
                if (reason == KitbashInterruption.Faulted)
                {
                    _main.RuntimeFailure = nameof(IKitbashInteraction.BuildOverlay);
                    host.Update(new GameTime());
                }
                else
                    host.Interrupt(reason);
                Assert.That(session.TryCommit(), Is.False);
            }
            Assert.That(geometry.GetVertexById(0), Is.EqualTo(Vector3.Zero));
            Assert.That(_main.Interruptions, Does.Contain(reason));
        }

        [TestCase(Keys.Q, Key.Q)]
        [TestCase(Keys.W, Key.W)]
        [TestCase(Keys.E, Key.E)]
        [TestCase(Keys.R, Key.R)]
        public void ClaimedKeysDoNotDispatchToTheMenuAndDisablingRestoresNormalDispatch(Keys key, Key wpfKey)
        {
            var editor = Open();
            var host = Get<KitbashInteractionHost>(editor);
            var menu = Get<MenuBarViewModel>(editor);
            var dispatcher = new MenuBarKeyboardDispatcher(() => true, () => menu, host.SuppressNativeToolHotkeys);
            var ownership = new ViewportKeyOwnership();
            var position = new Vector2(25, 30);
            var transition = new ViewportKeyTransition(key, true, ViewportModifiers.None);
            var callbacks = 0;
            bool NativeRelease()
            {
                if (ownership.Route(key, false, false, () => host.OnKey(transition with { IsPressed = false }, position)))
                    return false;
                callbacks++;
                return dispatcher.HandleKeyUp(wpfKey, wpfKey, ModifierKeys.None, isSourceTextBox: false);
            }

            Assert.That(ownership.Route(key, true, false, () => host.OnKey(transition, position)), Is.True);
            Assert.That(_main.Inputs.Single().LogicalPosition, Is.EqualTo(position));
            Assert.That(NativeRelease(), Is.False);
            Assert.That(callbacks, Is.Zero);

            _main.Enabled = false;
            host.Update(new GameTime());
            Assert.That(ownership.Route(key, true, false, () => host.OnKey(transition, position)), Is.False);
            Assert.That(NativeRelease(), Is.True);
            Assert.That(callbacks, Is.EqualTo(1));
            Assert.That(menu.TransformTool.IsVisible, Is.EqualTo(key != Keys.Q));
        }

        [Test]
        public void ModelKeyReceivesTheModifierSnapshotTakenAtThePress()
        {
            var editor = Open();
            var host = Get<KitbashInteractionHost>(editor);
            var altA = new ViewportKeyTransition(Keys.A, true, ViewportModifiers.Alt);
            Assert.That(host.OnKey(altA, new Vector2(15, 10)), Is.True);
            Assert.That(_main.Inputs.Single().Modifiers, Is.EqualTo(ViewportModifiers.Alt));
        }

        [TestCase(Key.Q)]
        [TestCase(Key.W)]
        [TestCase(Key.E)]
        [TestCase(Key.R)]
        public void WindowToolKeysAreSuppressedWithoutAViewportKeyClaim(Key key)
        {
            var editor = Open();
            var host = Get<KitbashInteractionHost>(editor);
            var menu = Get<MenuBarViewModel>(editor);
            var dispatcher = new MenuBarKeyboardDispatcher(() => true, () => menu, host.SuppressNativeToolHotkeys);

            Assert.That(dispatcher.HandleKeyDown(key, key, ModifierKeys.None, isSourceTextBox: false), Is.False);
            Assert.That(dispatcher.HandleKeyUp(key, key, ModifierKeys.None, isSourceTextBox: false), Is.False);
            Assert.That(_main.Inputs, Is.Empty);
            Assert.That(menu.TransformTool.IsVisible, Is.False);

            _main.Enabled = false;
            Assert.That(dispatcher.HandleKeyUp(key, key, ModifierKeys.None, isSourceTextBox: false), Is.True);
            Assert.That(menu.TransformTool.IsVisible, Is.EqualTo(key != Key.Q));
        }

        [Test]
        public void TextEntryKeepsItsInputWhenNativeToolKeysAreSuppressed()
        {
            var editor = Open();
            var host = Get<KitbashInteractionHost>(editor);
            var menu = Get<MenuBarViewModel>(editor);
            var dispatcher = new MenuBarKeyboardDispatcher(() => true, () => menu, host.SuppressNativeToolHotkeys);
            var editableComboBox = new ComboBox { IsEditable = true };
            FrameworkElement[] controls = [new TextBox(), new PasswordBox(), editableComboBox];

            foreach (var control in controls)
            {
                Assert.That(MenuBarView.IsTextInputSource(control), Is.True);
                Assert.That(dispatcher.HandleKeyDown(Key.W, Key.W, ModifierKeys.None, isSourceTextBox: true), Is.False);
                Assert.That(dispatcher.HandleKeyUp(Key.W, Key.W, ModifierKeys.None, isSourceTextBox: true), Is.False);
                Assert.That(WpfKeyboard.IsViewportEvent(Get<IWpfGame>(editor).GetFocusElement(), false, control), Is.False);
            }

            Assert.That(MenuBarView.IsTextInputSource(new ComboBox()), Is.False);
            Assert.That(_main.Inputs, Is.Empty);
            Assert.That(menu.TransformTool.IsVisible, Is.False);
        }

        [TestCase(1, "Translate:")]
        [TestCase(2, "Rotate:")]
        [TestCase(3, "Scale:")]
        public void SidebarToolRestoresTheGizmoAndInterruptsCircleSelection(int buttonIndex, string toolText)
        {
            var editor = Open();
            var context = _main.Contexts.Single();
            var gizmo = Get<GizmoComponent>(editor);
            var menu = Get<MenuBarViewModel>(editor);
            var mesh = AddTestMesh(editor);
            Get<SelectionManager>(editor).GetState<ObjectSelectionState>().ModifySelection([mesh], onlyRemove: false);
            var camera = Get<ArcBallCamera>(editor);
            camera.LookAt = Vector3.Zero;
            camera.Yaw = 0;
            camera.Pitch = 0;
            camera.Zoom = 10;
            gizmo.SetGizmoMode(GizmoMode.Translate);
            gizmo.Update(new GameTime());
            var screen = camera.GetViewportMetrics().RenderViewport.Project(mesh.Geometry.MeshCenter + Vector3.UnitX * 1.2f,
                camera.ProjectionMatrix, camera.ViewMatrix, Matrix.Identity);
            var handle = new Vector2(screen.X, screen.Y);
            Assert.That(gizmo.HitTestHandle(handle).Axis, Is.EqualTo(GizmoAxis.X));

            _main.CircleSelection = true;
            context.SetNativeGizmoSuppressed(true);
            Assert.That(context.IsNativeGizmoSuppressed, Is.True);
            Assert.That(gizmo.IsModelSuppressed, Is.True);
            Assert.That(gizmo.HitTestHandle(handle).Axis, Is.EqualTo(GizmoAxis.None));

            menu.SidebarButtons[buttonIndex].Action!.Command.Execute(null);
            Assert.Multiple(() =>
            {
                Assert.That(context.IsNativeGizmoSuppressed, Is.False);
                Assert.That(gizmo.IsModelSuppressed, Is.False);
                Assert.That(_main.CircleSelection, Is.False);
                Assert.That(_main.Interruptions, Does.Contain(KitbashInterruption.NativeToolSelected));
                Assert.That(menu.TransformTool.IsVisible, Is.True);
                Assert.That(menu.TransformTool.Text, Is.EqualTo(toolText));
            });

            context.SetNativeGizmoSuppressed(true);
            _main.Enabled = false;
            Get<KitbashInteractionHost>(editor).Update(new GameTime());
            Assert.That(gizmo.IsModelSuppressed, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EmptyEdgeSelectionDrawsTheDeduplicatedBaseLinesEvenOutsideTheViewport(bool throughGeometry)
        {
            var editor = Open();
            var host = Get<KitbashInteractionHost>(editor);
            var selection = Get<SelectionManager>(editor);
            var mesh = AddTestMesh(editor);
            mesh.Position = new Vector3(4, 0, 0);
            selection.SetState(new EdgeSelectionState(mesh));
            _main.ThroughGeometry = throughGeometry;
            var context = _main.Contexts.Single();
            var initialBuilds = host.EdgeTopologyBuildCount;
            Assert.That(context.TryGetMeshPose(mesh, out _), Is.True);
            Assert.That(host.EdgeTopologyBuildCount, Is.EqualTo(initialBuilds + 1));

            host.UpdateInteractionFrame(new GameTime(), hoverPosition: null);
            Assert.That(host.EdgeTopologyBuildCount, Is.EqualTo(initialBuilds + 1));

            var overlay = _main.LastOverlay!;
            var lines = throughGeometry ? overlay.ForegroundLines : overlay.WorldLines;
            Assert.Multiple(() =>
            {
                Assert.That(selection.GetState().SelectionCount(), Is.Zero);
                Assert.That(_main.LastFrame.GetValueOrDefault().IsPointerOverViewport, Is.False);
                Assert.That(lines, Has.Count.EqualTo(10));
                Assert.That(lines.All(vertex => vertex.Position.X is 4 or 5), Is.True);
                Assert.That(throughGeometry ? overlay.WorldLines : overlay.ForegroundLines, Is.Empty);
            });

            // The mesh keeps its indices array when a caller edits it in place.
            mesh.Geometry.IndexArray[5] = 0;
            host.UpdateInteractionFrame(new GameTime(), hoverPosition: null);
            Assert.That(host.EdgeTopologyBuildCount, Is.EqualTo(initialBuilds + 2));
            overlay = _main.LastOverlay!;
            Assert.That(throughGeometry ? overlay.ForegroundLines : overlay.WorldLines, Has.Count.EqualTo(6));
        }

        [Test]
        public void PassiveCircleUsesFreshHoverPositionWithoutGrantingModelInput()
        {
            var editor = Open();
            var host = Get<KitbashInteractionHost>(editor);
            var context = _main.Contexts.Single();
            var hover = new Vector2(24.5f, 38.25f);
            _main.CircleSelection = true;

            host.UpdateInteractionFrame(new GameTime(), hover);
            var frame = _main.LastFrame.GetValueOrDefault();
            Assert.Multiple(() =>
            {
                Assert.That(frame.IsPointerOverViewport, Is.True);
                Assert.That(frame.HasViewportFocus, Is.False);
                Assert.That(frame.IsPointerAvailable, Is.False);
                Assert.That(frame.LogicalPosition, Is.EqualTo(hover));
                Assert.That(_main.LastOverlay!.ScreenCircles.Single().Center, Is.EqualTo(hover));
                Assert.That(context.TryAcquirePointer(ViewportPointerCaptureMode.UntilRelease, out _), Is.False);
                Assert.That(context.FocusViewport(), Is.False);
            });

            host.UpdateInteractionFrame(new GameTime(), hoverPosition: null);
            Assert.That(_main.LastOverlay!.ScreenCircles, Is.Empty);
        }

        [Test]
        public void FocusViewportRestoresKeyboardFocusWithinTheActiveWindow()
        {
            var editor = Open();
            var context = _main.Contexts.Single();
            var viewport = Get<IWpfGame>(editor).GetFocusElement();
            var text = new TextBox();
            var panel = new StackPanel();
            panel.Children.Add(text);
            panel.Children.Add(viewport);
            var window = new Window { Content = panel, Width = 280, Height = 160, ShowInTaskbar = false, ShowActivated = false };
            try
            {
                window.Show();
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
                // Only the test window needs focus. Requesting foreground activation can fail on a private desktop.
                if (!ReferenceEquals(Keyboard.Focus(text), text) || !window.IsActive)
                    Assert.Ignore("This runner cannot acquire WPF keyboard focus.");

                Assert.That(context.FocusViewport(), Is.True);
                Assert.That(viewport.IsKeyboardFocused, Is.True);

                var source = PresentationSource.FromVisual(viewport);
                var down = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.R) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                viewport.RaiseEvent(down);
                Assert.That(down.Handled, Is.True);
                Assert.That(_main.Inputs.Single().Key, Is.EqualTo(Keys.R));

                _main.Enabled = false;
                Get<KitbashInteractionHost>(editor).Update(new GameTime());
                Assert.That(context.FocusViewport(), Is.False);
                var up = new KeyEventArgs(Keyboard.PrimaryDevice, source, 1, Key.R) { RoutedEvent = Keyboard.PreviewKeyUpEvent };
                viewport.RaiseEvent(up);
                Assert.That(up.Handled, Is.True, "the claimed press still owns this release");
                var native = new KeyEventArgs(Keyboard.PrimaryDevice, source, 2, Key.R) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                viewport.RaiseEvent(native);
                Assert.That(native.Handled, Is.False);
                Assert.That(_main.Inputs, Has.Count.EqualTo(1));
            }
            finally
            {
                window.Close();
            }
        }

        [Test]
        public void WpfStatusCanShowUnicodeAndClearsOnInterruption()
        {
            var editor = Open();
            var host = Get<KitbashInteractionHost>(editor);
            var context = _main.Contexts.Single();
            context.SetViewportStatus("输入 =2*3");
            Assert.That(host.ViewportStatusText, Is.EqualTo("输入 =2*3"));
            Assert.That(((KitbasherViewModel)editor).ViewportStatusText, Is.EqualTo("输入 =2*3"));
            host.Interrupt(KitbashInterruption.FocusLost);
            Assert.That(host.ViewportStatusText, Is.Null);
            context.SetViewportStatus("1.5");
            context.SetViewportStatus("");
            Assert.That(host.ViewportStatusText, Is.Null);
        }

        [TestCase(RenderBuckedId.Texture2D)]
        [TestCase(RenderBuckedId.Font)]
        public void TextRenderingReplacesMissingGlyphsAndRecoversTheBatchAfterADrawFailure(RenderBuckedId bucket)
        {
            var editor = Open();
            var render = Get<RenderEngineComponent>(editor);
            var device = Get<IWpfGame>(editor).GraphicsDevice;
            const string input = "A中文🚀\nB";
            var safeText = render.DefaultFont.GetSupportedText(input);
            Assert.That(safeText, Is.Not.EqualTo(input));
            Assert.That(safeText, Does.StartWith("A").And.EndWith("\nB"));

            render.AddRenderItem(bucket, new ThrowingOverlayItem());
            Assert.That(() => render.Render2DObjects(device, null!), Throws.TypeOf<InvalidOperationException>()
                .With.Message.EqualTo("test overlay failure"));

            render.Update(new GameTime());
            render.AddRenderItem(RenderBuckedId.Font, new FontRenderItem(render, input, Vector2.Zero, Color.White));
            Assert.DoesNotThrow(() => render.Render2DObjects(device, null!));
        }

        // The frame rate is at the top left, with the scene statistics on the line below it
        [Test]
        public void CommandMessagesAreDrawnBelowTheSceneStatistics()
        {
            var editor = Open();
            var render = Get<RenderEngineComponent>(editor);
            // The test device is 20 pixels square
            var viewport = new Microsoft.Xna.Framework.Graphics.Viewport(0, 0, 800, 600);
            const string message = "Command added: Move";

            var position = ScreenText.MessagePosition(render, viewport, message);

            var statisticsBottom = 25 + render.DefaultFont.LineSpacing;
            Assert.That(position.Y, Is.GreaterThanOrEqualTo(statisticsBottom));
            Assert.That(position.Y + render.DefaultFont.MeasureString(message).Y, Is.LessThanOrEqualTo(viewport.Height));
        }

        [Test]
        public void TextFilteringCachesGlyphsPerFontAndPreservesLineBreaks()
        {
            var texture = Get<RenderEngineComponent>(Open()).DefaultFont.Texture;
            var questionFont = CreateFont(['?', 'A'], null);
            var spaceFont = CreateFont([' ', '!', 'A'], null);
            var defaultFont = CreateFont(['A', 'B'], 'B');
            const string input = "A!\r\n\U0001F4CC";

            Assert.That(questionFont.GetSupportedText(input), Is.EqualTo("A?\r\n?"));
            Assert.That(spaceFont.GetSupportedText(input), Is.EqualTo("A!\r\n "));
            Assert.That(defaultFont.GetSupportedText(input), Is.EqualTo("AB\r\nB"));
            defaultFont.DefaultCharacter = null;
            Assert.That(defaultFont.GetSupportedText(input), Is.EqualTo("A\r\n"));
            Assert.That(questionFont.GetSupportedText(input), Is.EqualTo("A?\r\n?"));

            SpriteFont CreateFont(List<char> characters, char? fallback)
            {
                var bounds = characters.Select(_ => new Microsoft.Xna.Framework.Rectangle(0, 0, 1, 1)).ToList();
                return new SpriteFont(texture, bounds, bounds, characters, 1, 0,
                    characters.Select(_ => Vector3.UnitY).ToList(), fallback);
            }
        }

        private Rmv2MeshNode AddTestMesh(IEditorInterface editor)
        {
            var geometry = new MeshObject(Mock.Of<IGraphicsCardGeometry>(), "")
            {
                VertexArray =
                [
                    new() { Position = new Vector4(0, 0, 0, 1) },
                    new() { Position = new Vector4(1, 0, 0, 1) },
                    new() { Position = new Vector4(0, 1, 0, 1) },
                    new() { Position = new Vector4(1, 1, 0, 1) },
                ],
                IndexArray = [0, 1, 2, 2, 1, 3],
            };
            var mesh = new Rmv2MeshNode(geometry, new WeightedMaterial(), null!, null!);
            return Get<SceneManager>(editor).RootNode.AddObject(mesh);
        }

        private sealed class ThrowingOverlayItem : IRenderItem
        {
            public void Draw(GraphicsDevice device, CommonShaderParameters parameters, RenderingTechnique renderingTechnique) =>
                throw new InvalidOperationException("test overlay failure");
        }

        private IEditorInterface Open() => _runner.CommandFactory.Create<OpenEditorCommand>().Execute(KitbasherPlugin.KitbashEditor);
        private T Get<T>(IEditorInterface editor) where T : notnull => _runner.ScopeRepository.GetRequiredService<T>(editor);

        private sealed class InteractionPlugin(Config[] configs) : AssetEditorPlugin
        {
            public override PluginInfo Info => new("kitbash-interaction-tests", "Kitbash interaction tests");

            public override void ConfigureServices(IServiceCollection services)
            {
                foreach (var config in configs)
                    services.AddKitbashInteractionProvider(config.Id, _ =>
                    {
                        config.Check("constructor");
                        return new Provider(config, config.Failure);
                    });
            }
        }

        private sealed class Config(string id, bool enabled)
        {
            internal string Id { get; } = id;
            internal bool Enabled { get; set; } = enabled;
            internal string? Failure { get; set; }
            internal string? RuntimeFailure { get; set; }
            internal List<KitbashInteractionContext> Contexts { get; } = [];
            internal List<KitbashInterruption> Interruptions { get; } = [];
            internal List<KitbashInputEvent> Inputs { get; } = [];
            internal KitbashOverlayBuilder? LastOverlay { get; set; }
            internal KitbashViewportFrame? LastFrame { get; set; }
            internal bool ThroughGeometry { get; set; }
            internal bool CircleSelection { get; set; }

            internal void Check(string operation)
            {
                if (operation == Failure)
                    throw new InvalidOperationException(operation);
            }
        }

        private sealed class Provider(Config config, string? failure) : IKitbashInteractionProvider
        {
            public string Id { get { Check(nameof(Id)); return config.Id; } }
            public bool IsEnabled { get { Check(nameof(IsEnabled)); return config.Enabled; } }

            public IKitbashInteraction Create(KitbashInteractionContext context)
            {
                Check(nameof(Create));
                config.Contexts.Add(context);
                return new Interaction(config, Check);
            }

            private void Check(string operation)
            {
                if (operation == failure || operation == config.RuntimeFailure)
                    throw new InvalidOperationException(operation);
            }
        }

        private sealed class Interaction(Config config, Action<string> check) : IKitbashInteraction
        {
            public bool TryHandleInput(in KitbashInputEvent input)
            {
                check(nameof(TryHandleInput));
                config.Inputs.Add(input);
                return input.Key is Keys.Q or Keys.W or Keys.E or Keys.R ||
                    (input.Key == Keys.A && input.Modifiers == ViewportModifiers.Alt);
            }

            public bool TryBeginHandleDrag(in KitbashHandleHit hit)
            {
                check(nameof(TryBeginHandleDrag));
                return false;
            }

            public void Update(in KitbashViewportFrame frame)
            {
                check(nameof(Update));
                config.LastFrame = frame;
            }
            public void BuildOverlay(KitbashOverlayBuilder overlay)
            {
                config.LastOverlay = overlay;
                if (config.ThroughGeometry)
                    overlay.HighlightSelectionThroughGeometry(Color.Yellow);
                if (config.CircleSelection && config.LastFrame is { IsPointerOverViewport: true } frame)
                    overlay.AddScreenCircle(frame.LogicalPosition, 15, Color.White);
                check(nameof(BuildOverlay));
            }

            public FrameworkElement CreateViewportWidget()
            {
                check(nameof(CreateViewportWidget));
                return new Border();
            }

            public void OnInterrupted(KitbashInterruption reason)
            {
                config.Interruptions.Add(reason);
                if (reason == KitbashInterruption.NativeToolSelected)
                    config.CircleSelection = false;
                check(nameof(OnInterrupted));
            }

            public void Dispose() => check(nameof(Dispose));
        }

        private sealed class TestLogger(ILogger logger) : IScopedLogger
        {
            public ILogger ForContext<T>() => logger.ForContext<T>();
        }

        private sealed class TestLog : ILogEventSink
        {
            internal List<LogEvent> Events { get; } = [];

            public void Emit(LogEvent logEvent)
            {
                if (logEvent.Level >= LogEventLevel.Warning &&
                    logEvent.Properties.TryGetValue("SourceContext", out var source) &&
                    source is ScalarValue { Value: string name } && name == typeof(KitbashInteractionHost).FullName)
                    Events.Add(logEvent);
            }
        }
    }
}
