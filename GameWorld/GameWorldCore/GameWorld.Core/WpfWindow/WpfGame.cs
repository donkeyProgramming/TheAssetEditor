using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GameWorld.Core.Rendering;
using GameWorld.Core.WpfWindow.Events;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Shared.Core.Events;
using Shared.Core.Services;

namespace GameWorld.Core.WpfWindow
{

    /// <summary>
    /// The replacement for <see cref="Game"/>. Unlike <see cref="Game"/> the <see cref="WpfGame"/> is a WPF control and can be hosted inside WPF windows.
    /// </summary>
    public class WpfGame : D3D11Host, IWpfGame
    {
        private readonly ResourceLibrary _resourceLibrary;
        private readonly IStandardDialogs _exceptionService;
        private readonly IEventHub _eventHub;
        private readonly LocalizationManager _localizationManager;
        private readonly string _contentDir;

        private ContentManager _content;
        private bool _hasFailed;
        private readonly List<IUpdateable> _sortedUpdateable;
        private readonly List<IDrawable> _sortedDrawable;


        public FrameworkElement GetFocusElement() { return this; }

        /// <summary>
        /// Creates a new instance of a game host panel.
        /// </summary>
        public WpfGame(ResourceLibrary resourceLibrary, IStandardDialogs exceptionService, IEventHub eventHub, IGraphicsResourceCreator graphicsResourceCreator, LocalizationManager localizationManager, string contentDir = "Content") : base(graphicsResourceCreator)
        {
            if (string.IsNullOrEmpty(contentDir))
                throw new ArgumentNullException(nameof(contentDir));
            _resourceLibrary = resourceLibrary;
            _exceptionService = exceptionService;
            _eventHub = eventHub;
            _localizationManager = localizationManager;
            _contentDir = contentDir;

            Focusable = true;
            Components = new GameComponentCollection();
            _sortedDrawable = new List<IDrawable>();
            _sortedUpdateable = new List<IUpdateable>();
        }

        /// <summary>
        /// Gets or sets whether this instance takes focus instantly on mouse over.
        /// If set to false, the user must click into the game panel to gain focus.
        /// This applies to both <see cref="Input.WpfMouse"/> and <see cref="Input.WpfKeyboard"/> behaviour.
        /// Defaults to true.
        /// </summary>
        public bool FocusOnMouseOver { get; set; } = false;

        /// <summary>
        /// Mirrors the game component collection behaviour of monogame.
        /// </summary>
        public GameComponentCollection Components { get; }

        /// <summary>
        /// The content manager for this game.
        /// </summary>
        public ContentManager Content
        {
            get { return _content; }
            set
            {
                _content = value;
            }
        }

        /// <summary>
        /// Dispose is called to dispose of resources.
        /// </summary>
        /// <param name="disposing"></param>
        protected override void Dispose(bool disposing)
        {
            _sortedUpdateable.Clear();
            _sortedDrawable.Clear();

            // The components come from the editor's scope, which disposes them
            Components.ComponentAdded -= ComponentAdded;
            Components.ComponentRemoved -= ComponentRemoved;
            Components.Clear();

            Services.RemoveService(typeof(IGraphicsDeviceService));
            Services.RemoveService(typeof(IGraphicsDeviceManager));
            Content?.Dispose(); // and what it loaded, such as the font
        }

        /// <summary>
        /// The draw method that is called to render your scene.
        /// </summary>
        /// <param name="gameTime"></param>
        protected virtual void Draw(GameTime gameTime)
        {
            for (var i = 0; i < _sortedDrawable.Count; i++)
            {
                if (_sortedDrawable[i].Visible)
                    _sortedDrawable[i].Draw(gameTime);
            }
        }

        /// <summary>
        /// Initialize is called once when the control is created.
        /// </summary>
        protected override void Initialize()
        {
            new WpfGraphicsDeviceService(this); // adds itself to Services
            base.Initialize();

            Content = new ContentManager(Services, _contentDir);
            _resourceLibrary.Initialize(GraphicsDevice, Content);

            foreach (var c in Components)
                ComponentAdded(this, new GameComponentCollectionEventArgs(c));

            Components.ComponentAdded += ComponentAdded;
            Components.ComponentRemoved += ComponentRemoved;

            _eventHub.Publish(new SceneInitializedEvent());
        }

        /// <summary>
        /// Internal method used to integrate <see cref="Update"/> and <see cref="Draw"/> with the WPF control.
        /// </summary>
        /// <param name="time"></param>
        protected sealed override void Render(GameTime time)
        {
            try
            {
                // just run as fast as possible, WPF raises one frame per display refresh so that's the max we will get
                Update(time);
                Draw(time);
            }

            catch(Exception ex) 
            {
                // The next frame would likely fail too, and its error window would be in the way of closing the tab
                SuspendRendering();
                _hasFailed = true;
                InvalidateVisual();
                _exceptionService.ShowExceptionWindow(ex);
            }
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            if (!_hasFailed)
                return;

            var text = new FormattedText(_localizationManager.Get("Viewport.RenderingStopped"), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 16, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip)
            {
                MaxTextWidth = Math.Max(RenderSize.Width, 1),
                TextAlignment = TextAlignment.Center
            };
            drawingContext.DrawRectangle(new SolidColorBrush(System.Windows.Media.Color.FromArgb(200, 0, 0, 0)), null, new Rect(RenderSize));
            drawingContext.DrawText(text, new System.Windows.Point(0, Math.Max((RenderSize.Height - text.Height) / 2, 0)));
        }

        protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseDown(e);
            if (!_hasFailed)
                return;

            e.Handled = true;
            _hasFailed = false;
            InvalidateVisual();
            ResumeRendering();
        }


        /// <summary>
        /// The update method that is called to update your game logic.
        /// </summary>
        /// <param name="gameTime"></param>
        protected virtual void Update(GameTime gameTime)
        {
            for (var i = 0; i < _sortedUpdateable.Count; i++)
            {
                if (_sortedUpdateable[i].Enabled)
                    _sortedUpdateable[i].Update(gameTime);
            }
        }

        private void ComponentRemoved(object sender, GameComponentCollectionEventArgs args)
        {
            var update = args.GameComponent as IUpdateable;
            if (update != null)
            {
                update.UpdateOrderChanged -= UpdateOrderChanged;
                _sortedUpdateable.Remove(update);
            }
            var draw = args.GameComponent as IDrawable;
            if (draw != null)
            {
                draw.DrawOrderChanged -= DrawOrderChanged;
                _sortedDrawable.Remove(draw);
            }
        }

        private void ComponentAdded(object sender, GameComponentCollectionEventArgs args)
        {
            // monogame also calls initialize
            // I would have assumed that there'd be some property IsInitialized to prevent multiple calls to Initialize, but there isn't
            args.GameComponent.Initialize();
            var update = args.GameComponent as IUpdateable;
            if (update != null)
            {
                _sortedUpdateable.Add(update);
                update.UpdateOrderChanged += UpdateOrderChanged;
                SortUpdatables();
            }
            var draw = args.GameComponent as IDrawable;
            if (draw != null)
            {
                _sortedDrawable.Add(draw);
                draw.DrawOrderChanged += DrawOrderChanged;
                SortDrawables();
            }
        }
        public T GetComponent<T>() where T : IGameComponent
        {
            var type = typeof(T);
            foreach (var comp in Components)
            {
                if (comp.GetType() == type)
                    return (T)comp;
                if (type.IsAssignableFrom(comp.GetType()))
                    return (T)comp;
            }

            return default;
        }

        public T AddComponent<T>(T comp) where T : IGameComponent
        {
            Components.Add(comp);
            return comp;
        }

        public void RemoveComponent<T>(T comp) where T : IGameComponent
        {
            Components.Remove(comp);
        }

        private void SortDrawables()
        {
            _sortedDrawable.Sort((a, b) => a.DrawOrder.CompareTo(b.DrawOrder));
        }

        private void DrawOrderChanged(object sender, EventArgs e)
        {
            SortDrawables();
        }

        private void UpdateOrderChanged(object sender, EventArgs eventArgs)
        {
            SortUpdatables();
        }

        private void SortUpdatables()
        {
            _sortedUpdateable.Sort((a, b) => a.UpdateOrder.CompareTo(b.UpdateOrder));
        }
    }
}
