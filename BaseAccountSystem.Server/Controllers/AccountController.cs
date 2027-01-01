using System.Net;
using BaseAccountSystem.Server.DTOs.Account;
using BaseAccountSystem.Server.DTOs.API;
using BaseAccountSystem.Server.DTOs.Email;
using BaseAccountSystem.Server.Helpers;
using BaseAccountSystem.Server.Interfaces.Services;
using BaseAccountSystem.Server.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BaseAccountSystem.Server.Controllers
{
    public class AccountController : AppBaseController
    {
        private readonly IAccountService _accountService;
        private readonly SignInManager<Account> _signInManager;
        private readonly IConfiguration _config;
        private readonly IActivityLogService _activityLogService;

        public AccountController(IAccountService accountService, SignInManager<Account> signInManager, IConfiguration config, IActivityLogService activityLogService)
        {
            _accountService = accountService;
            _signInManager = signInManager;
            _config = config;
            _activityLogService = activityLogService;
        }

        [HttpPost("login")]
        [EnableRateLimiting("account")]
        public async Task<IActionResult> Login([FromBody] LoginDto dto)
        {
            AuthResultDto result = await _accountService.Login(dto, IpAddress);

            if (!result.Success)
            {
                await _activityLogService.CreateActivityLog(result.UserId, ActivityTypes.Login, false, result.ErrorMessage, UserClient, IpAddress);

                return result.ErrorType switch
                {
                    AuthErrorType.NotFound or AuthErrorType.InvalidCredentials => Unauthorized(new { message = result.ErrorMessage }),
                    AuthErrorType.EmailNotConfirmed => StatusCode(StatusCodes.Status403Forbidden, new { message = result.ErrorMessage, code = "EMAIL_NOT_CONFIRMED" }),
                    _ => BadRequest(new { message = result.ErrorMessage })
                };
            }

            SetCookie(result.Token, result.RefreshToken);

            await _activityLogService.CreateActivityLog(result.UserId, ActivityTypes.Login, true, "User login successful", UserClient, IpAddress);

            return Ok(new { message = "Login successful" });
        }

        [HttpPost("register")]
        [EnableRateLimiting("account")]
        public async Task<IActionResult> Register([FromBody] NewAccountDto dto)
        {
            AuthResultDto result = await _accountService.Register(dto, IpAddress, UserClient);

            if (!result.Success)
            {
                await _activityLogService.CreateActivityLog(result.UserId, ActivityTypes.Register, false, result.ErrorMessage, UserClient, IpAddress);

                return result.ErrorType switch
                {
                    AuthErrorType.AlreadyExists => Conflict(new { message = result.ErrorMessage }),
                    _ => BadRequest(new { message = result.ErrorMessage })
                };
            }

            await _activityLogService.CreateActivityLog(result.UserId, ActivityTypes.Register, true, "Account registration successful", UserClient, IpAddress);

            return StatusCode(StatusCodes.Status201Created, new { message = "Account registration successful" });
        }

        [HttpPost("request-confirmation-email")]
        [EnableRateLimiting("account")]
        public async Task<IActionResult> RequestConfirmationEmail([FromBody] RequestConfirmationEmailDto dto)
        {
            if (string.IsNullOrEmpty(dto.Email))
            {
                return BadRequest(new { message = "Server failed to receive a valid email" });
            }

            AuthResultDto result = await _accountService.RequestConfirmationEmail(dto);

            await _activityLogService.CreateActivityLog(result.UserId, ActivityTypes.ConfirmationEmailRequest, result.Success, $"Handled confirmation email request. Errors: {result.ErrorType}", UserClient, IpAddress);

            return Ok(new { message = "If an account with this email exists, a confirmation email will be sent to confirm your account." });
        }

        [HttpPost("confirm-email")]
        public async Task<IActionResult> ConfirmEmail([FromBody] ConfirmEmailDto dto)
        {
            AuthResultDto result = await _accountService.ConfirmAccount(dto);

            if (!result.Success)
            {
                await _activityLogService.CreateActivityLog(result.UserId, ActivityTypes.Register, false, "Failed to confirm account activation code", UserClient, IpAddress);

                return result.ErrorType switch
                {
                    AuthErrorType.NotFound => NotFound(new { message = result.ErrorMessage }),
                    _ => BadRequest(new { message = result.ErrorMessage })
                };
            }

            await _activityLogService.CreateActivityLog(result.UserId, ActivityTypes.Register, true, "Account confirmation successful", UserClient, IpAddress);

            return Ok(new { message = "Account confirmed successfully" });
        }

        [HttpPost("confirm-email-change")]
        public async Task<IActionResult> ConfirmEmailChange([FromBody] ConfirmEmailChangeDto dto)
        {
            AuthResultDto result = await _accountService.ConfirmEmailChange(dto);

            if (!result.Success)
            {
                await _activityLogService.CreateActivityLog(result.UserId, ActivityTypes.AccountUpdate, false, "Failed to confirm new email", UserClient, IpAddress);

                return result.ErrorType switch
                {
                    AuthErrorType.NotFound => NotFound(new { Message = result.ErrorMessage }),
                    _ => BadRequest(new { message = result.ErrorMessage })
                };                
            }

            await _activityLogService.CreateActivityLog(result.UserId, ActivityTypes.AccountUpdate, true, "Email updated successfully", UserClient, IpAddress);

            return Ok(new { message = "Email updated successfully" });
        }

        [HttpPost("request-reset-password")]
        [EnableRateLimiting("account")]
        public async Task<IActionResult> RequestPasswordReset([FromBody] RequestPasswordResetDto dto)
        {
            if (string.IsNullOrEmpty(dto.Email))
            {
                return BadRequest(new { message = "Server failed to receive a valid email" });
            }

            AuthResultDto result = await _accountService.RequestPasswordReset(dto.Email);

            await _activityLogService.CreateActivityLog(result.UserId, ActivityTypes.PasswordResetRequest, result.Success, $"Password request handled. Errors: {result.ErrorType}", UserClient, IpAddress);
            
            return Ok(new { message = "If an account with this email exists, instructions to reset the password for this account will be sent to the email." });
        }

        [HttpPost("confirm-reset-password")]
        public async Task<IActionResult> ConfirmPasswordReset([FromBody] PasswordResetDto dto)
        {
            AuthResultDto result = await _accountService.ConfirmPasswordReset(dto);

            
            await _activityLogService.CreateActivityLog(
                result.UserId, 
                ActivityTypes.PasswordResetRequest, 
                result.Success, 
                result.Success ? "Password reset successful" : result.ErrorMessage, 
                UserClient, 
                IpAddress
                );

            if (!result.Success)
            {
                return result.ErrorType switch
                {
                    AuthErrorType.NotFound => NotFound(new { message = "Invalid or expired password reset link" }),
                    _ => BadRequest(new { message = "Invalid or expired password reset link" })
                };
            }

            return Ok(new { message = "Password reset successfully" });
        }

        [HttpGet("check-logged")]
        [Authorize]
        public async Task<IActionResult> CheckLoggedIn()
        {
            return Ok(new { isLogged = true });
        }

        [HttpGet("check-admin")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> CheckAdmin()
        {
            return Ok(new { isAdmin = true });
        }

        [HttpPost("logout")]
        [Authorize]
        public async Task<IActionResult> LogOut()
        {
            string refreshCookieKey = _config["JWT:RefreshCookieName"] ?? "BASRefreshAuth";
            var refreshToken = Request.Cookies[refreshCookieKey];

            if (refreshToken != null)
            {
                await _accountService.RevokeToken(refreshToken);
            }            

            await ClearAuthCookie();

            await _activityLogService.CreateActivityLog(UserId, ActivityTypes.Logout, true, "Logged out successfully", UserClient, IpAddress);

            return Ok(new { message = "logged out successfully" });
        }

        [HttpPost("refresh")]
        public async Task<IActionResult> GetNewToken()
        {
            
            string refreshCookieKey = _config["JWT:RefreshCookieName"] ?? "BASRefreshAuth";
            var refreshToken = Request.Cookies[refreshCookieKey];

            if (string.IsNullOrEmpty(refreshToken))
            {   
                return Unauthorized(new { message = "Refresh token could not be found" });
            }

            AuthResultDto result = await _accountService.RefreshToken(refreshToken, IpAddress);

            if (!result.Success)
            {
                await _activityLogService.CreateActivityLog(result.UserId, ActivityTypes.RefreshToken, false, result.ErrorMessage, UserClient, IpAddress);

                return Unauthorized(new { message = result.ErrorMessage });
            }

            SetCookie(result.Token, result.RefreshToken);

            await _activityLogService.CreateActivityLog(result.UserId, ActivityTypes.RefreshToken, true, "New auth token successfully created", UserClient, IpAddress);

            return Ok(new { message = "New auth token successfully created" });
        }

        [HttpPut("update")]
        [Authorize]
        public async Task<IActionResult> UpdateAccount([FromBody] UpdateAccountDto dto)
        {
            if (string.IsNullOrWhiteSpace(UserId) || string.IsNullOrWhiteSpace(dto.CurrentPassword))
            {
                await _activityLogService.CreateActivityLog(UserId, ActivityTypes.AccountUpdate, false, "UserId or Password blank", UserClient, IpAddress);

                return BadRequest(new { message = "Current password is required" });
            }

            AuthResultDto result = await _accountService.UpdateAccount(UserId, dto, IpAddress);

            if (!result.Success)
            {   
                await _activityLogService.CreateActivityLog(UserId, ActivityTypes.AccountUpdate, false, result.ErrorMessage, UserClient, IpAddress);

                return BadRequest(new { message = result.ErrorMessage });
            }

            SetCookie(result.Token, result.RefreshToken);

            await _activityLogService.CreateActivityLog(result.UserId, ActivityTypes.AccountUpdate, true, "Account updated successfully", UserClient, IpAddress);

            return Ok(new { message = "Account successfully updated" });
        }

        
        private void SetCookie(string token, string refreshToken)
        {
            var cookieOptions = new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Expires = TokenHandler.GetAuthTokenExpiration()
            };

            var refreshCookieOptions = new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Expires = TokenHandler.GetRefreshTokenExpiration()
            };

            string authCookieKey = _config["JWT:CookieName"] ?? "BASAuth";
            string refreshCookieKey = _config["JWT:RefreshCookieName"] ?? "BASRefreshAuth";

            Response.Cookies.Append(authCookieKey, token, cookieOptions);
            Response.Cookies.Append(refreshCookieKey, refreshToken, refreshCookieOptions);
        }

        private async Task ClearAuthCookie()
        {
            await _signInManager.SignOutAsync();

            var cookieOptions = new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Expires = DateTimeOffset.UtcNow.AddDays(-1)
            };

            string authCookieKey = _config["JWT:CookieName"] ?? "BASAuth";
            string refreshCookieKey = _config["JWT:RefreshCookieName"] ?? "BASRefreshAuth";

            Response.Cookies.Append(authCookieKey, "", cookieOptions);
            Response.Cookies.Append(refreshCookieKey, "", cookieOptions);
        }
    }
}
