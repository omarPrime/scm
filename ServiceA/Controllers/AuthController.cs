using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ServiceA.Services;

namespace ServiceA.Controllers;

public class TokenRequest
{
    public string Username { get; set; } = "user1";
    public string Role { get; set; } = "User"; // User or Admin
    public int ExpiryMinutes { get; set; } = 60;
}

[ApiController]
[Route("api/[controller]")]
[AllowAnonymous]
public class AuthController : ControllerBase
{
    private readonly JwtTokenService _jwtService;

    public AuthController(JwtTokenService jwtService)
    {
        _jwtService = jwtService;
    }

    /// <summary>
    /// Generate a signed JWT access token for testing (User or Admin role).
    /// </summary>
    [HttpPost("token")]
    public IActionResult GenerateToken([FromBody] TokenRequest? request)
    {
        var req = request ?? new TokenRequest();
        var token = _jwtService.GenerateToken(req.Username, req.Role, req.ExpiryMinutes);

        return Ok(new
        {
            token,
            username = req.Username,
            role = req.Role,
            expiresInMinutes = req.ExpiryMinutes,
            issuer = _jwtService.Issuer,
            audience = _jwtService.Audience
        });
    }

    /// <summary>
    /// Helper: Quick User token.
    /// </summary>
    [HttpGet("token/user")]
    public IActionResult GetUserToken()
    {
        var token = _jwtService.GenerateToken("student_user", "User", 60);
        return Ok(new { token, role = "User", username = "student_user" });
    }

    /// <summary>
    /// Helper: Quick Admin token.
    /// </summary>
    [HttpGet("token/admin")]
    public IActionResult GetAdminToken()
    {
        var token = _jwtService.GenerateToken("instructor_admin", "Admin", 60);
        return Ok(new { token, role = "Admin", username = "instructor_admin" });
    }

    /// <summary>
    /// Helper: Expired token for testing token expiration rejection.
    /// </summary>
    [HttpGet("token/expired")]
    public IActionResult GetExpiredToken()
    {
        var token = _jwtService.GenerateToken("expired_user", "User", -5); // 5 mins in the past
        return Ok(new { token, note = "This token is already expired." });
    }
}
