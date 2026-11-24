namespace Segra.Backend.Core.Models

{

    internal static class RecordingSlots

    {

        public const int Max = 2;

        /// <summary>
        /// The main canvas can't be resized while another slot records, so slot 0 then gets its own canvas too
        /// instead of inheriting the size the main canvas was left at.
        /// </summary>
        public static bool UsesDedicatedCanvas(int slot, bool anotherSlotActive) => slot >= 1 || anotherSlotActive;

    }

}


