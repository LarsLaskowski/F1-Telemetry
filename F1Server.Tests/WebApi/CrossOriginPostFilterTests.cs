using F1Server.WebApi.Core;

using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

namespace F1Server.Tests.WebApi;

/// <summary>
/// Class to test the filter that refuses cross-site POST requests a browser sends without a preflight
/// </summary>
[TestClass]
public class CrossOriginPostFilterTests
{
    #region Consts

    /// <summary>
    /// Origin the policy of the tests allows
    /// </summary>
    private const string ListedOrigin = "https://f1.example.org";

    /// <summary>
    /// Origin that is not listed
    /// </summary>
    private const string ForeignOrigin = "https://example.org";

    #endregion // Consts

    #region Static methods

    /// <summary>
    /// Runs the filter, with a policy that allows <see cref="ListedOrigin"/>, for a request
    /// </summary>
    /// <param name="method">Method of the request</param>
    /// <param name="origin">Value of the <c>Origin</c> header, <see langword="null"/> for none</param>
    /// <param name="contentType">Value of the <c>Content-Type</c> header, <see langword="null"/> for none</param>
    /// <returns>The result the filter set, <see langword="null"/> when the request may reach the action</returns>
    private static IActionResult? RunFilter(string method, string? origin, string? contentType)
    {
        var policy = new CorsPolicyBuilder(ListedOrigin).AllowAnyMethod()
                                                        .AllowAnyHeader()
                                                        .Build();
        var httpContext = new DefaultHttpContext();

        httpContext.Request.Method = method;
        httpContext.Request.Headers.Origin = origin;
        httpContext.Request.Headers.ContentType = contentType;

        var context = new AuthorizationFilterContext(new ActionContext(httpContext, new RouteData(), new ActionDescriptor()), []);

        new CrossOriginPostFilter(policy).OnAuthorization(context);

        return context.Result;
    }

    #endregion // Static methods

    #region Test methods

    /// <summary>
    /// A POST of an origin that is not listed without a JSON content type is refused with 403
    /// </summary>
    /// <param name="origin">Origin of the request</param>
    /// <param name="contentType">Content type of the request</param>
    [TestMethod]
    [TestCategory("AC3")]
    [DataRow(ForeignOrigin, null)]
    [DataRow(ForeignOrigin, "text/plain")]
    [DataRow(ForeignOrigin, "text/plain; a=application/json")]
    [DataRow(ForeignOrigin, "application/x-www-form-urlencoded")]
    [DataRow(ForeignOrigin, "multipart/form-data")]
    [DataRow("null", null)]
    [DataRow("null", "text/plain")]
    [DataRow("null", "text/plain; a=application/json")]
    [DataRow("null", "application/x-www-form-urlencoded")]
    [DataRow("null", "multipart/form-data")]
    [DataRow("http://f1.example.org", null)]
    [DataRow("https://f1.example.org:8443", null)]
    [DataRow("https://f1.example.org, https://example.org", null)]
    public void CrossOriginPostFilterUnlistedOriginWithoutJsonIsForbidden(string origin, string? contentType)
    {
        var result = RunFilter("POST", origin, contentType);

        var statusCodeResult = Assert.IsInstanceOfType<StatusCodeResult>(result, $"A POST of the unlisted origin '{origin}' with the content type '{contentType}' must not reach the action!");

        Assert.AreEqual(StatusCodes.Status403Forbidden, statusCodeResult.StatusCode, "The refused request must be answered with 403!");
    }

    /// <summary>
    /// A request without an origin, of a listed origin, with a JSON content type or with another method reaches the action
    /// </summary>
    /// <param name="method">Method of the request</param>
    /// <param name="origin">Origin of the request</param>
    /// <param name="contentType">Content type of the request</param>
    [TestMethod]
    [TestCategory("AC4")]
    [DataRow("POST", null, null)]
    [DataRow("POST", null, "text/plain")]
    [DataRow("POST", ListedOrigin, null)]
    [DataRow("POST", ListedOrigin, "text/plain")]
    [DataRow("POST", ForeignOrigin, "application/json")]
    [DataRow("POST", ForeignOrigin, "application/json; charset=utf-8")]
    [DataRow("GET", ForeignOrigin, null)]
    [DataRow("DELETE", ForeignOrigin, null)]
    public void CrossOriginPostFilterPermittedRequestIsNotRefused(string method, string? origin, string? contentType)
    {
        var result = RunFilter(method, origin, contentType);

        Assert.IsNull(result, $"A {method} of the origin '{origin}' with the content type '{contentType}' must reach the action!");
    }

    #endregion // Test methods
}