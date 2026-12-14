using System.Security.Cryptography;
using EuroleagueQuiz.Application.Interfaces;
using Microsoft.AspNetCore.Identity;
namespace EuroleagueQuiz.Infrastructure.Identity;

public sealed class LeagueAccessCodes : ILeagueAccessCodes
{
    private readonly PasswordHasher<string> hasher = new();
    public string Generate()=>RandomNumberGenerator.GetString("ABCDEFGHJKMNPQRSTUVWXYZ23456789",6);
    public string Hash(string code)=>hasher.HashPassword("League",code);
    public bool Verify(string hash,string code)
    {
        try{return hasher.VerifyHashedPassword("League",hash,code)!=PasswordVerificationResult.Failed;}
        catch(FormatException){return false;}
    }
}
