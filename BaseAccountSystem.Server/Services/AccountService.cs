using System.Text;
using BaseAccountSystem.Server.Data;
using BaseAccountSystem.Server.DTOs.Account;
using BaseAccountSystem.Server.DTOs.API;
using BaseAccountSystem.Server.DTOs.Email;
using BaseAccountSystem.Server.Helpers;
using BaseAccountSystem.Server.Helpers.Exceptions;
using BaseAccountSystem.Server.Interfaces.Repos;
using BaseAccountSystem.Server.Interfaces.Services;
using BaseAccountSystem.Server.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace BaseAccountSystem.Server.Services
{
    public class AccountService : IAccountService
    {
        private readonly UserManager<Account> _userManager;
        private readonly ITokenService _tokenService;
        private readonly SignInManager<Account> _signInManager;
        private readonly IAccountRepo _accountRepo;
        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _config;
        private readonly IEmailService _emailService;
        private readonly IActivityLogService _activityLogService;
        private readonly ILogger<AccountService> _logger;


        public AccountService(UserManager<Account> userManager, ITokenService tokenService, SignInManager<Account> signInManager, IAccountRepo accountRepo, ApplicationDbContext context, IConfiguration config, IEmailService emailService, IActivityLogService activityLogService, ILogger<AccountService> logger)
        {
            _userManager = userManager;
            _tokenService = tokenService;
            _signInManager = signInManager;
            _accountRepo = accountRepo;
            _context = context;
            _config = config;
            _emailService = emailService;
            _activityLogService = activityLogService;
            _logger = logger;
        }

        public async Task<AuthResultDto> Login(LoginDto dto, string ip)
        {
            if (string.IsNullOrWhiteSpace(dto.UserName) || string.IsNullOrWhiteSpace(dto.Password))
            {
                return new AuthResultDto
                {
                    Success = false,
                    ErrorMessage = "Missing credentials",
                    ErrorType = AuthErrorType.ProcessFailed
                };
            }

            var account = await _userManager.Users.FirstOrDefaultAsync(x => x.UserName == dto.UserName);

            if (account == null)
            {
                return new AuthResultDto
                {
                    Success = false,
                    ErrorMessage = $"Invalid Username/Password combination",
                    ErrorType = AuthErrorType.NotFound
                };
            }

            var result = await _signInManager.CheckPasswordSignInAsync(account, dto.Password, true);

            
            if (!result.Succeeded)
            {
                if (result.IsNotAllowed)
                {
                    bool validPassword = false;

                    //Ensure unconfirmed accounts are locked out after too many attempts
                    if (!await _userManager.IsLockedOutAsync(account))
                    {
                        validPassword = await _userManager.CheckPasswordAsync(account, dto.Password);
                        if (!validPassword) await _userManager.AccessFailedAsync(account);
                    }


                    return new AuthResultDto()
                    {
                        Success = false,
                        ErrorMessage = validPassword ? "Email address has not been confirmed" : "Invalid Username/Password combination",
                        ErrorType = validPassword ? AuthErrorType.EmailNotConfirmed : AuthErrorType.InvalidCredentials,
                        UserId = account.Id
                    };
                }
                else if (result.IsLockedOut)
                {
                    return new AuthResultDto()
                    {
                        Success = false,
                        ErrorMessage = "Too many failed attempts. Try again in a few minutes.",
                        ErrorType = AuthErrorType.InvalidCredentials,
                        UserId = account.Id
                    };
                }

                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = "Invalid Username/Password combination",
                    ErrorType = AuthErrorType.InvalidCredentials,
                    UserId = account.Id
                };
            }

            string token = await _tokenService.CreateToken(account);
            string refreshToken = await GenerateAndSaveRefreshToken(account.Id, ip);

            return new AuthResultDto()
            {
                Success = true,
                Token = token,
                RefreshToken = refreshToken,
                ErrorType = AuthErrorType.None,
                UserId = account.Id
            };
        }

        public async Task<AuthResultDto> Register(NewAccountDto dto, string ip, string clientType)
        {
            if (string.IsNullOrWhiteSpace(dto.UserName) || string.IsNullOrWhiteSpace(dto.Email) || string.IsNullOrWhiteSpace(dto.Password))
            {
                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = "Credentials not present in DTO",
                    ErrorType = AuthErrorType.ProcessFailed
                };
            }

            var account = new Account
            {
                UserName = dto.UserName,
                Email = dto.Email.Trim()
            };

            var createdAccount = await _userManager.CreateAsync(account, dto.Password);

            if (!createdAccount.Succeeded)
            {
                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = string.Join(", ", createdAccount.Errors.Select(e => e.Description)),
                    ErrorType = createdAccount.Errors.Any(e => e.Code is "DuplicateUserName" or "DuplicateEmail") ? AuthErrorType.AlreadyExists : AuthErrorType.ProcessFailed
                };
            }

            await _userManager.AddToRoleAsync(account, "User");

            try
            {
                //Handle confirmation code and email
                string rawToken = await _userManager.GenerateEmailConfirmationTokenAsync(account);
                string encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(rawToken));
                string confirmLink = $"{_config["ClientSettings:BaseUrl"]}/confirm-email?userId={account.Id}&code={encodedToken}";

                await _emailService.CreateEmail(new NewEmailDto()
                {
                    ToEmail = account.Email,
                    ToUser = account.UserName,
                    Subject = "Confirm your account",
                    HtmlBody = $"""
                    <p>Hello {account.UserName},</p>

                    <p>Please follow this link to finish account registration and confirm your account: <a href='{confirmLink}'>Account Confirmation</a></p>
                """
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Account created, but the confirmation email failed to send for {UserId}", account.Id);

                await _activityLogService.CreateActivityLog(account.Id, ActivityTypes.Register, false, "Registration success but email confirmation failed to send", clientType, ip);
            }              

            return new AuthResultDto()
            {
                Success = true,
                Token = null,
                RefreshToken = null,
                ErrorType = AuthErrorType.None,
                UserId = account.Id
            };
        }
        
        public async Task<AuthResultDto> UpdateAccount(string userId, UpdateAccountDto dto, string ip)
        {
            Account? account = await _userManager.Users.FirstOrDefaultAsync(x => x.Id == userId);

            if (account == null)
            {
                return new AuthResultDto() 
                { 
                    Success = false,
                    ErrorMessage = "Account could not be found with that UserId",
                    ErrorType = AuthErrorType.NotFound
                };
            }

            var result = await _signInManager.CheckPasswordSignInAsync(account, dto.CurrentPassword, true);

            if (!result.Succeeded)
            {   
                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = result.IsLockedOut ? "Too many failed attempts. Try again in a few minutes." : "Current password is incorrect",
                    ErrorType = AuthErrorType.InvalidCredentials,
                    UserId = account.Id
                };
            }

            using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                AuthResultDto resultDto = new AuthResultDto();

                //Handle password change
                if (!string.IsNullOrWhiteSpace(dto.NewPassword))
                {
                    var passwordResult = await _userManager.ChangePasswordAsync(account, dto.CurrentPassword, dto.NewPassword);

                    if (!passwordResult.Succeeded)
                    {
                        var error = passwordResult.Errors.FirstOrDefault()?.Description ?? "Password update failed.";
                        throw new AccountUpdateException(error);
                    }                 
                }
                
                //Handle email change
                if (!string.IsNullOrWhiteSpace(dto.Email) && account.Email.Trim() != dto.Email.Trim())
                {
                    string newEmail = dto.Email.Trim();

                    //Check if new email is already registered
                    Account? existingEmailAccount = await _userManager.FindByEmailAsync(newEmail);
                    if (existingEmailAccount != null) throw new AccountUpdateException("Email is already in use");

                    try
                    {   
                        //Handle confirmation code and email
                        string rawToken = await _userManager.GenerateChangeEmailTokenAsync(account, newEmail);
                        string encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(rawToken));
                        string confirmLink = $"{_config["ClientSettings:BaseUrl"]}/confirm-email-change?userId={account.Id}&code={encodedToken}&email={Uri.EscapeDataString(newEmail)}";

                        await _emailService.CreateEmail(new NewEmailDto()
                        {
                            ToEmail = newEmail,
                            ToUser = account.UserName,
                            Subject = "Email address change requested",
                            HtmlBody = $"""
                            <p>Hello {account.UserName},</p>

                            <p>Please follow this link to confirm your new email address for your account: <a href='{confirmLink}'>Confirm email address change</a></p>
                            """
                        });
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Email change message failed to send for {UserId}", account.Id);
                        throw new AccountUpdateException("The confirmation email couldn't be sent. No changes were saved.");
                    }                    
                }

                //Handle token replacement
                //Test for active refresh tokens
                List<RefreshToken> refreshTokens = await _accountRepo.GetAllRefreshTokensByUser(account.Id);
                List<RefreshToken> activeRefreshTokens = refreshTokens.Where(rt => rt.Revoked == null).ToList();

                //new auth token
                string newAuthToken = await _tokenService.CreateToken(account);

                //Generate new refresh token and create new refresh token
                string newRefreshToken = _tokenService.CreateRefreshToken();
                RefreshToken newTokenObject = new RefreshToken()
                {
                    UserId = account.Id,
                    TokenHash = TokenHasher.HashToken(newRefreshToken),
                    Expires = TokenHandler.GetRefreshTokenExpiration(),
                    Created = DateTime.UtcNow,
                    CreatedByIp = ip
                };
                await _accountRepo.CreateRefreshToken(newTokenObject);
                              

                //Revoke all previously enabled
                if (activeRefreshTokens.Count != 0)
                { 
                    foreach (RefreshToken token in activeRefreshTokens)
                    {
                        token.Revoke();
                        await _accountRepo.UpdateRefreshToken(token);
                    }
                 }

                await transaction.CommitAsync();

                return new AuthResultDto()
                {
                    Success = true,
                    ErrorType = AuthErrorType.None,
                    UserId = account.Id,
                    Token = newAuthToken,
                    RefreshToken = newRefreshToken
                };
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _context.ChangeTracker.Clear();

                string message = "Something went wrong. Your account was not updated";

                if (ex is AccountUpdateException) message = ex.Message;
                else _logger.LogError(ex, "Account update failed for {UserId}", account.Id);

                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = message,
                    ErrorType = AuthErrorType.ProcessFailed,
                    UserId = account.Id
                };
            }            
        }

        public async Task<AuthResultDto> RefreshToken(string rawRefreshToken, string ip)
        {
            //Verify refresh token match
            RefreshToken? currentToken = await _accountRepo.GetTokenByRawToken(rawRefreshToken);

            if (currentToken == null)
            {
                return new AuthResultDto
                {
                    Success = false,
                    ErrorMessage = "Refresh token not found in database",
                    ErrorType = AuthErrorType.NotFound
                };
            }

            //Test if token has been revoked/replaced
            if (currentToken.Revoked != null || !string.IsNullOrEmpty(currentToken.ReplacedByToken))
            {
                string errorMessage = "Invalid refresh token session";

                //Check it revoked or replaced token has already been refreshed by a new token after n seconds
                bool wasReplaced = !string.IsNullOrEmpty(currentToken.ReplacedByToken);
                bool pastGracePeriod = currentToken.Revoked < DateTime.UtcNow.AddSeconds(-30);

                if (wasReplaced && pastGracePeriod)
                {
                    await RevokeTokenChain(currentToken);
                    errorMessage = "Refresh token reuse detected";
                }

                return new AuthResultDto
                {
                    Success = false,
                    ErrorMessage = errorMessage,
                    ErrorType = AuthErrorType.ProcessFailed,
                    UserId = currentToken.UserId
                };
            }

            //Test if token is expired
            if (currentToken.Expires < DateTime.UtcNow)
            {
                return new AuthResultDto
                {
                    Success = false,
                    ErrorMessage = "Refresh token expired",
                    ErrorType = AuthErrorType.ProcessFailed,
                    UserId = currentToken.UserId
                };
            }


            using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                //Generate new refresh token
                string newRefreshToken = _tokenService.CreateRefreshToken();

                RefreshToken newTokenObject = new RefreshToken()
                {
                    UserId = currentToken.UserId,
                    TokenHash = TokenHasher.HashToken(newRefreshToken),
                    Expires = TokenHandler.GetRefreshTokenExpiration(),
                    Created = DateTime.UtcNow,
                    CreatedByIp = ip
                };                              

                await _accountRepo.CreateRefreshToken(newTokenObject);

                //Update current token
                currentToken.Revoke();
                currentToken.Replace(TokenHasher.HashToken(newRefreshToken));

                await _accountRepo.UpdateRefreshToken(currentToken);

                //Generate new auth token
                Account? account = await _userManager.Users.FirstOrDefaultAsync(x => x.Id == currentToken.UserId);

                if (account == null)
                {
                    throw new Exception("Account could not be found in database");
                }

                string newAuthToken = await _tokenService.CreateToken(account);

                await transaction.CommitAsync();

                return new AuthResultDto
                {
                    Success = true,
                    ErrorType = AuthErrorType.None,
                    Token = newAuthToken,
                    RefreshToken = newRefreshToken,
                    UserId= currentToken.UserId
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Token refresh failed for {UserId}", currentToken.UserId);

                await transaction.RollbackAsync();
                _context.ChangeTracker.Clear();
                
                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = "An unexpected error occurred while processing session data",
                    ErrorType = AuthErrorType.ProcessFailed,
                    UserId = currentToken.UserId
                };
            }            
        }
    
        private async Task<string> GenerateAndSaveRefreshToken(string userId, string ip)
        {
            string refreshToken = _tokenService.CreateRefreshToken();

            RefreshToken newRefreshToken = new RefreshToken()
            {
                UserId = userId,
                TokenHash = TokenHasher.HashToken(refreshToken),
                Expires = TokenHandler.GetRefreshTokenExpiration(),
                Created = DateTime.UtcNow,
                CreatedByIp = ip
            };

            await _accountRepo.CreateRefreshToken(newRefreshToken);

            return refreshToken;
        }

        public async Task RevokeToken(string refreshToken)
        {
            RefreshToken? currentToken = await _accountRepo.GetTokenByRawToken(refreshToken);

            if (currentToken == null)
            {
                return;
            }

            currentToken.Revoke();

            await _accountRepo.UpdateRefreshToken(currentToken);
        }

        public async Task RevokeTokenChain(RefreshToken currentToken)
        {   
            while (!string.IsNullOrEmpty(currentToken.ReplacedByToken))
            {
                RefreshToken? nextToken = await _accountRepo.GetRefreshTokenByHash(currentToken.ReplacedByToken);

                if (nextToken == null) return;

                currentToken = nextToken;
            }

            if (currentToken.Revoked != null) return;

            currentToken.Revoke();
            await _accountRepo.UpdateRefreshToken(currentToken);            
        }

        public async Task<AuthResultDto> RequestConfirmationEmail(RequestConfirmationEmailDto dto)
        {
            if (string.IsNullOrEmpty(dto.Email))
            {
                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = "No email found in password reset request",
                    ErrorType = AuthErrorType.ProcessFailed
                };
            }

            Account? user = await _userManager.FindByEmailAsync(dto.Email.Trim());

            if (user == null)
            {
                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = "User could not be found with that email",
                    ErrorType = AuthErrorType.NotFound,
                    UserId = null
                };
            }

            string rawToken = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            string encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(rawToken));
            string confirmLink = $"{_config["ClientSettings:BaseUrl"]}/confirm-email?userId={user.Id}&code={encodedToken}";

            try
            {
                await _emailService.CreateEmail(new NewEmailDto()
                {
                    ToEmail = user.Email,
                    ToUser = user.UserName,
                    Subject = "Confirm your account",
                    HtmlBody = $"""
                    <p>Hello {user.UserName},</p>

                    <p>Please follow this link to finish account registration and confirm your account: <a href='{confirmLink}'>Account Confirmation</a></p>
                """
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Confirmation email failed to send for {UserId}", user.Id);

                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = ex.Message,
                    ErrorType = AuthErrorType.ProcessFailed,
                    UserId = user.Id
                };
            }
            

            return new AuthResultDto()
            {
                Success = true,
                Token = null,
                RefreshToken = null,
                ErrorType = AuthErrorType.None,
                UserId = user.Id
            };

        }

        public async Task<AuthResultDto> ConfirmAccount(ConfirmEmailDto dto)
        {
            var user = await _userManager.FindByIdAsync(dto.UserId);
            if (user == null)
            {
                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = "User could not be found by that ID",
                    ErrorType = AuthErrorType.NotFound,
                    UserId = null
                };
            }

            string decodedToken;
            try
            {
                decodedToken = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(dto.ConfirmationCode));
            }
            catch (FormatException)
            {
                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = "Invalid confirmation token format.",
                    ErrorType = AuthErrorType.ProcessFailed,
                    UserId = user.Id
                };
            }

            var result = await _userManager.ConfirmEmailAsync(user, decodedToken);

            if (!result.Succeeded)
            {
                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = string.Join(", ", result.Errors.Select(e => e.Description)),
                    ErrorType = AuthErrorType.ProcessFailed,
                    UserId = user.Id
                };
            }

            return new AuthResultDto()
            {
                Success = true,
                ErrorType = AuthErrorType.None,
                UserId = user.Id               
            };
        }

        public async Task<AuthResultDto> ConfirmEmailChange(ConfirmEmailChangeDto dto)
        {
            var user = await _userManager.FindByIdAsync(dto.UserId);
            if (user == null)
            {
                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = "User could not be found by that ID",
                    ErrorType = AuthErrorType.NotFound,
                    UserId = null
                };
            }

            string decodedToken;
            try
            {
                decodedToken = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(dto.ConfirmationCode));
            }
            catch (FormatException)
            {
                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = "Invalid confirmation token for email change.",
                    ErrorType = AuthErrorType.ProcessFailed,
                    UserId = user.Id
                };
            }

            var result = await _userManager.ChangeEmailAsync(user, dto.NewEmail, decodedToken);

            if (!result.Succeeded)
            {
                _context.ChangeTracker.Clear();

                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = string.Join(", ", result.Errors.Select(e => e.Description)),
                    ErrorType = AuthErrorType.ProcessFailed,
                    UserId = user.Id
                };
            }

            return new AuthResultDto()
            {
                Success = true,
                ErrorType = AuthErrorType.None,
                UserId = user.Id
            };
        }

        public async Task<AuthResultDto> RequestPasswordReset(string userEmail)
        {
            if (string.IsNullOrEmpty(userEmail))
            {
                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = "No email found in password reset request",
                    ErrorType = AuthErrorType.ProcessFailed
                };
            }

            Account? user = await _userManager.FindByEmailAsync(userEmail.Trim());

            if (user == null)
            {
                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = "User could not be found with that email",
                    ErrorType = AuthErrorType.NotFound,
                    UserId = null
                };
            }

            string rawToken = await _userManager.GeneratePasswordResetTokenAsync(user);
            string encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(rawToken));
            string confirmLink = $"{_config["ClientSettings:BaseUrl"]}/reset-password?userId={user.Id}&code={encodedToken}";

            try
            {
                await _emailService.CreateEmail(new NewEmailDto()
                {
                    ToEmail = user.Email,
                    ToUser = user.UserName,
                    Subject = "Reset password",
                    HtmlBody = $"""
                    <p>Hello {user.UserName},</p>

                    <p>A request has been made to reset the password on your account. To reset your password, please use the following link: <a href='{confirmLink}'>Reset Password</a></p>
                """
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Password reset email failed to send for {UserId}", user.Id);

                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = ex.Message,
                    ErrorType = AuthErrorType.ProcessFailed,
                    UserId = user.Id
                };
            }
            

            return new AuthResultDto()
            {
                Success = true,
                ErrorType = AuthErrorType.None,
                UserId = user.Id
            };
        }

        public async Task<AuthResultDto> ConfirmPasswordReset(PasswordResetDto dto)
        {
            var user = await _userManager.FindByIdAsync(dto.UserId);
            if (user == null)
            {
                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = "User could not be found by that ID",
                    ErrorType = AuthErrorType.NotFound,
                    UserId = null
                };
            }

            string decodedToken;
            try
            {
                decodedToken = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(dto.Code));
            }
            catch (FormatException)
            {
                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = "Invalid confirmation token format.",
                    ErrorType = AuthErrorType.ProcessFailed,
                    UserId = user.Id
                };
            }

            var result = await _userManager.ResetPasswordAsync(user, decodedToken, dto.NewPassword);

            if (!result.Succeeded)
            {
                return new AuthResultDto()
                {
                    Success = false,
                    ErrorMessage = string.Join(", ", result.Errors.Select(e => e.Description)),
                    ErrorType = AuthErrorType.ProcessFailed,
                    UserId = user.Id
                };
            }

            //Regain access to locked account
            await _userManager.SetLockoutEndDateAsync(user, null);


            //Revoke refresh tokens
            List<RefreshToken> refreshTokens = await _accountRepo.GetAllRefreshTokensByUser(user.Id);
            List<RefreshToken> activeRefreshTokens = refreshTokens.Where(rt => rt.Revoked == null).ToList();

            
            if (activeRefreshTokens.Count != 0)
            {
                foreach (RefreshToken token in activeRefreshTokens)
                {
                    token.Revoke();
                    await _accountRepo.UpdateRefreshToken(token);
                }
            }

            return new AuthResultDto()
            {
                Success = true,
                ErrorType = AuthErrorType.None,
                UserId = user.Id
            };
        }

    }
}
