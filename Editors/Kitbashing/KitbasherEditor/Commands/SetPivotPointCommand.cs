using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;
using Shared.Core.Events;

namespace Editors.KitbasherEditor.Commands
{
    // Gives meshes a new pivot point, so that Undo puts each one's own pivot back
    internal class SetPivotPointCommand : IAeUndoCommandCommand
    {
        record MeshPivotHistory(Rmv2MeshNode Mesh, Vector3 Pivot);

        public string HintText => "Set Pivot Point";
        public bool IsMutation => true;

        readonly List<MeshPivotHistory> _history = [];
        Vector3 _newPivot;

        public void Configure(IEnumerable<Rmv2MeshNode> meshes, Vector3 newPivot)
        {
            _newPivot = newPivot;
            foreach (var mesh in meshes)
                _history.Add(new MeshPivotHistory(mesh, mesh.PivotPoint));
        }

        public void Execute()
        {
            foreach (var item in _history)
                item.Mesh.PivotPoint = _newPivot;
        }

        public void Undo()
        {
            foreach (var item in _history)
                item.Mesh.PivotPoint = item.Pivot;
        }
    }
}
