using System.Net;
using System.Text.RegularExpressions;
using RommClient.Contracts;
using RommClient.Web.Services;

namespace RommClient.Web.Tests;

/// <summary>Tests for feedback form.</summary>
public sealed partial class FeedbackFormTests : IDisposable
{
    private readonly WebFactory _web = new(Samples.Releases);
    private readonly HttpClient _http;

    public FeedbackFormTests() => _http = _web.CreateClient();

    public void Dispose() { _http.Dispose(); _web.Dispose(); }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TokenPattern();

    /// <summary>Fills in and sends the form the way a browser does (with the page's anti-forgery token and cookie).</summary>
    private async Task<(HttpResponseMessage Response, string Html)> Submit(string message, string? rating = "4", string? contact = null, string? website = null)
    {
        string form = await _http.GetStringAsync("/feedback");
        string token = TokenPattern().Match(form).Groups[1].Value;
        Assert.NotEmpty(token);

        HttpResponseMessage response = await _http.PostAsync("/feedback", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["_handler"] = "feedback",
            ["Model.Rating"] = rating ?? "",
            ["Model.Message"] = message,
            ["Model.Contact"] = contact ?? "",
            ["Model.Website"] = website ?? "",
        }));
        return (response, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_message_is_sent_to_the_API_and_the_visitor_is_given_the_reference()
    {
        (HttpResponseMessage? response, string? html) = await Submit("It is great.", "5", "me@example.com");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Thank you", html);
        Assert.Contains("ABCD-2345", html);
        FeedbackReport sent = Assert.Single(_web.Reports.Sent);
        Assert.Equal(("It is great.", 5, "me@example.com", "website"), (sent.Message, sent.Rating, sent.Contact, sent.Client.AppVersion));
    }

    [Fact]
    public async Task An_empty_message_is_not_sent()
    {
        (HttpResponseMessage _, string? html) = await Submit("  ");
        Assert.Contains("Write a message first.", html);
        Assert.Empty(_web.Reports.Sent);
    }

    [Fact]
    public async Task A_bad_email_address_is_not_sent()
    {
        (HttpResponseMessage _, string? html) = await Submit("Hello", contact: "not an address");
        Assert.Contains("doesn", html);
        Assert.Empty(_web.Reports.Sent);
    }

    [Fact]
    public async Task A_program_that_fills_the_hidden_box_is_told_it_worked_and_nothing_is_sent()
    {
        (HttpResponseMessage _, string? html) = await Submit("Buy cheap things", website: "http://spam.example");
        Assert.Contains("Thank you", html);
        Assert.Empty(_web.Reports.Sent);
    }

    [Fact]
    public async Task When_the_API_refuses_the_visitor_is_told_why_and_can_try_again()
    {
        _web.Reports.Result = SendResult.Failed("Too many messages were sent just now. Please try again in a few minutes.");
        (HttpResponseMessage _, string? html) = await Submit("Hello");
        Assert.Contains("Too many messages were sent just now", html);
        Assert.DoesNotContain("Thank you", html);
    }

    [Fact]
    public async Task One_visitor_can_only_send_a_few_messages_in_a_while()
    {
        for (int i = 0; i < SubmitThrottle.Allowed; i++) Assert.Contains("Thank you", (await Submit("Message " + i)).Html);
        (HttpResponseMessage _, string? html) = await Submit("One too many");
        Assert.Contains("Please wait a few minutes", html);
        Assert.Equal(SubmitThrottle.Allowed, _web.Reports.Sent.Count);
    }
}
