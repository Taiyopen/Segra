using Segra.Backend.Core.Models;
using Xunit;

namespace Segra.Tests;

public class RecordingSlotsTests
{
    [Fact]
    public void Slot_0_alone_uses_the_main_canvas()
    {
        Assert.False(RecordingSlots.UsesDedicatedCanvas(slot: 0, anotherSlotActive: false));
    }

    // The main canvas can't be resized while another slot records, so slot 0 would inherit its last size
    [Fact]
    public void Slot_0_gets_its_own_canvas_while_another_slot_records()
    {
        Assert.True(RecordingSlots.UsesDedicatedCanvas(slot: 0, anotherSlotActive: true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Secondary_slots_always_use_their_own_canvas(bool anotherSlotActive)
    {
        Assert.True(RecordingSlots.UsesDedicatedCanvas(slot: 1, anotherSlotActive));
    }
}
