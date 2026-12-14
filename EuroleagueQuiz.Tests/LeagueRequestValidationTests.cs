using System.Text.Json;
using EuroleagueQuiz.Application.DTOs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace EuroleagueQuiz.Tests;

public sealed class LeagueRequestValidationTests
{
    [Fact]
    public void Posted_create_payload_passes_real_mvc_record_validation()
    {
        const string json = """
            {"name":"KosarkaNaDlanu","games":["grid","team-history","missing-club","career-order","mystery-player","five-player","higher-lower"]}
            """;
        var request=JsonSerializer.Deserialize<CreateLeagueRequest>(json,new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal("KosarkaNaDlanu",request.Name);
        Assert.Equal(7,request.Games.Length);
        Assert.True(Validate(request).ModelState.IsValid);
    }

    [Fact]
    public void Join_and_update_records_also_pass_mvc_validation()
    {
        Assert.True(Validate(new JoinLeagueRequest("AB2CD3")).ModelState.IsValid);
        Assert.True(Validate(new JoinLeagueRequest("ABCDEFGH2345")).ModelState.IsValid);
        Assert.True(Validate(new UpdateLeagueGamesRequest(["grid","five-player"])).ModelState.IsValid);
        Assert.True(Validate(new UpdateLeagueNameRequest("New league name")).ModelState.IsValid);
    }

    public static IEnumerable<object[]> InvalidRequests()
    {
        yield return [new CreateLeagueRequest("ab",["grid"]),"Name"];
        yield return [new CreateLeagueRequest(new string('a',61),["grid"]),"Name"];
        yield return [new CreateLeagueRequest("Hoop Club",[]),"Games"];
        yield return [new CreateLeagueRequest("Hoop Club",new string[8]),"Games"];
        yield return [new CreateLeagueRequest(null!,null!),"Name"];
        yield return [new CreateLeagueRequest("Hoop Club",null!),"Games"];
        yield return [new JoinLeagueRequest("ABC"),"Code"];
        yield return [new JoinLeagueRequest(new string('A',13)),"Code"];
        yield return [new JoinLeagueRequest(null!),"Code"];
        yield return [new UpdateLeagueNameRequest("ab"),"Name"];
        yield return [new UpdateLeagueNameRequest(new string('a',61)),"Name"];
        yield return [new UpdateLeagueNameRequest(null!),"Name"];
        yield return [new UpdateLeagueGamesRequest([]),"Games"];
        yield return [new UpdateLeagueGamesRequest(null!),"Games"];
    }

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public void Invalid_requests_produce_model_errors_instead_of_exceptions(object request,string field)
    {
        var context=Validate(request);
        Assert.False(context.ModelState.IsValid);
        Assert.True(context.ModelState[field]?.Errors.Count>0);
    }

    private static ActionContext Validate(object request)
    {
        var services=new ServiceCollection();
        services.AddLogging();services.AddControllers();
        using var provider=services.BuildServiceProvider();
        var context=new ActionContext(new DefaultHttpContext{RequestServices=provider},new RouteData(),new ActionDescriptor());
        provider.GetRequiredService<IObjectModelValidator>().Validate(context,null,string.Empty,request);
        return context;
    }
}
