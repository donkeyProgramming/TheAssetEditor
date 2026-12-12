using GameWorld.Core.Animation;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using Shared.Core.Services;

namespace GameWorld.Core.Components
{
    public class AnimationsContainerComponent : BaseComponent
    {
        readonly Dictionary<string, AnimationPlayer> _playerMap = new Dictionary<string, AnimationPlayer>();

        readonly IStandardDialogs _standardDialogs;
        readonly LocalizationManager _localizationManager;

        public AnimationsContainerComponent(IStandardDialogs standardDialogs, LocalizationManager localizationManager)
        {
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
            UpdateOrder = (int)ComponentUpdateOrderEnum.Animation;
        }

        public AnimationPlayer RegisterAnimationPlayer(AnimationPlayer player, string name)
        {
            _playerMap.Add(name, player);
            return player;
        }

        public void Remove(AnimationPlayer player)
        {
            var item = _playerMap.Where(x => x.Value == player);
            if (item != null)
                _playerMap.Remove(item.First().Key);
        }

        public IReadOnlyCollection<AnimationPlayer> Players => _playerMap.Values;

        public AnimationPlayer? Get(string name)
        {
            var hasKey = _playerMap.ContainsKey(name);
            if (!hasKey)
                return null;
            return _playerMap[name];
        }

        public override void Update(GameTime gameTime)
        {
            var itemsToRemove = _playerMap.Where(x => x.Value.MarkedForRemoval).ToList();
            foreach (var item in itemsToRemove)
                _playerMap.Remove(item.Key);

            foreach (var item in _playerMap)
            {
                item.Value.Update(gameTime);

                // After the frame: a dialog inside it would let WPF start drawing another one
                if (item.Value.TakePlaybackError() is { } error)
                    Dispatcher.CurrentDispatcher.BeginInvoke(() => _standardDialogs.ShowExceptionWindow(error, _localizationManager.Get("Viewport.AnimationFailed")));
            }
            base.Update(gameTime);
        }
    }
}
