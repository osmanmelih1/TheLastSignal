using TheLastSignal.Player;

namespace TheLastSignal.Interaction
{
    public interface IInteractable
    {
        string Prompt { get; }
        bool TryInteract(Inventory inventory);
    }
}
