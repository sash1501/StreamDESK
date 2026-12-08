using PhoneBox.Agent;
using Xunit;

namespace PhoneBox.Agent.Tests;

public class StreamDeskFamilyTests
{
    [Fact]
    public async Task Test_asks_for_address_and_token_first()
    {
        Assert.Equal("Enter the address (https://…)", await StreamDeskFamily.TestAsync(new FamilyDeskConfig { Url = "family", Token = "x" }));
        Assert.Equal("Enter the token", await StreamDeskFamily.TestAsync(new FamilyDeskConfig { Url = "https://family.example.org", Token = " " }));
    }

    [Fact]
    public void Only_the_data_path_is_open_to_the_phone()
    {
        Assert.True(StreamDeskFamily.PhonePath("/api/family"));
        Assert.False(StreamDeskFamily.PhonePath("/api/family/test"));
    }
}
