using ProperSave;

namespace ItemQueue
{
    /// Keeps remaining queues, turns and waiting picks in ProperSave saves. Only touched when ProperSave is installed.
    internal static class SaveSupport
    {
        internal static void Init()
        {
            SaveFile.OnGatherSaveData += data => data[ItemQueuePlugin.Guid] = Queue.State.Save();
            Loading.OnLoadingEnded += save =>
            {
                string text = save?.TryGetModdedData<string>(ItemQueuePlugin.Guid);
                if (text == null) return;
                Queue.State = RunState.Load(text);
                Queue.SendAll();
            };
        }
    }
}
