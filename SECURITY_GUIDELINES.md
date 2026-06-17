# SmartRide Security Guidelines

## 🔒 Security Measures Implemented

### 1. **API Key Protection**
- ✅ OpenAI API key removed from `appsettings.json`
- ✅ API key stored in `appsettings.Development.json` (git-ignored)
- ✅ `.gitignore` configured to exclude sensitive configuration files

**Action Required:**
- Store production API keys in Azure Key Vault, AWS Secrets Manager, or environment variables
- Never commit `appsettings.Development.json` or `appsettings.Production.json`

### 2. **Enhanced Session Security**
```csharp
- HttpOnly cookies (prevents XSS attacks)
- Secure cookies (HTTPS only)
- SameSite=Strict (CSRF protection)
- 30-minute timeout
```

### 3. **Security Headers**
The following headers are now automatically added to all responses:

| Header | Value | Protection |
|--------|-------|------------|
| X-Frame-Options | DENY | Prevents clickjacking |
| X-Content-Type-Options | nosniff | Prevents MIME sniffing |
| X-XSS-Protection | 1; mode=block | XSS protection |
| Referrer-Policy | strict-origin-when-cross-origin | Privacy protection |
| Content-Security-Policy | [See CSP] | XSS & injection prevention |
| Permissions-Policy | geolocation=(self) | Feature access control |

### 4. **CSRF Protection**
- Anti-forgery token validation enabled globally
- Add `@Html.AntiForgeryToken()` in all forms
- Validate tokens in POST actions

### 5. **Data Protection**
- Keys stored locally in `./keys` directory
- Application-specific encryption keys
- ⚠️ Add `keys/` to `.gitignore`

### 6. **CORS Policy**
- Configured for specific origin (update in `Program.cs`)
- Credentials allowed for authenticated requests
- Update the domain before production deployment

---

## 🚨 IMMEDIATE ACTIONS REQUIRED

### Step 1: Revoke Exposed API Key
Your OpenAI API key was in the code. **Revoke it immediately:**
1. Go to https://platform.openai.com/api-keys
2. Find the key starting with `sk-proj-eqypBZ...`
3. Click "Revoke" or "Delete"
4. Generate a new API key
5. Add it to `appsettings.Development.json` locally

### Step 2: Update Git Ignore
The `.gitignore` file has been created. Verify these files are excluded:
```bash
git status
```

### Step 3: Remove Cached Sensitive Files
```bash
# If appsettings.Development.json was previously committed:
git rm --cached appsettings.Development.json
git commit -m "Remove sensitive configuration file"
```

---

## 🔐 Best Practices for Production

### Environment Variables (Recommended)
Instead of `appsettings.json`, use environment variables:

```csharp
// In Program.cs
var openAiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY") 
    ?? builder.Configuration["OpenAI:ApiKey"];
```

Set in Azure App Service:
```bash
az webapp config appsettings set --name YourAppName --resource-group YourResourceGroup --settings OPENAI_API_KEY="your-key-here"
```

### Azure Key Vault Integration
```bash
dotnet add package Azure.Extensions.AspNetCore.Configuration.Secrets
```

```csharp
builder.Configuration.AddAzureKeyVault(
    new Uri($"https://{keyVaultName}.vault.azure.net/"),
    new DefaultAzureCredential());
```

### Input Validation
- ✅ Always validate user input
- ✅ Use parameterized queries (already using EF Core)
- ✅ Sanitize file uploads
- ✅ Implement rate limiting for API endpoints

### Authentication & Authorization
Consider implementing:
- ASP.NET Core Identity
- JWT tokens for API authentication
- Role-based access control (RBAC)
- Two-factor authentication (2FA)

### Logging & Monitoring
- ⚠️ Never log sensitive data (passwords, API keys, tokens)
- Implement Application Insights or Serilog
- Monitor for suspicious activities
- Set up alerts for security events

### Database Security
```sql
-- Use encrypted connections
-- Implement row-level security
-- Regular backups with encryption
-- Principle of least privilege for DB users
```

### HTTPS Enforcement
- ✅ `UseHttpsRedirection()` enabled
- ✅ HSTS configured for non-dev environments
- Production: Use valid SSL certificates (Let's Encrypt, Azure, etc.)

---

## 📋 Security Checklist

Before deploying to production:

- [ ] All API keys stored in secure vaults (not in code)
- [ ] HTTPS enforced with valid certificates
- [ ] CORS configured with specific origins
- [ ] Rate limiting implemented
- [ ] Input validation on all endpoints
- [ ] Error pages don't expose sensitive information
- [ ] Database connection strings secured
- [ ] File uploads validated and size-limited
- [ ] Security headers tested (use securityheaders.com)
- [ ] Dependencies updated (check for vulnerabilities)
- [ ] Authentication implemented
- [ ] Authorization rules defined
- [ ] Logging configured (without sensitive data)
- [ ] Regular security audits scheduled

---

## 🛡️ Additional Security Enhancements

### Rate Limiting
```bash
dotnet add package AspNetCoreRateLimit
```

### SQL Injection Prevention
✅ Already protected by using EF Core with parameterized queries

### File Upload Security
```csharp
// Validate file types
var allowedExtensions = new[] { ".jpg", ".png", ".pdf" };
var fileExtension = Path.GetExtension(file.FileName).ToLower();
if (!allowedExtensions.Contains(fileExtension))
    return BadRequest("Invalid file type");

// Limit file size
if (file.Length > 5 * 1024 * 1024) // 5MB
    return BadRequest("File too large");
```

### Password Security
If implementing custom authentication:
- Use ASP.NET Core Identity (built-in password hashing)
- Minimum 8 characters
- Require uppercase, lowercase, numbers, special characters
- Implement account lockout after failed attempts

---

## 📞 Security Incident Response

If a security breach is detected:
1. Immediately revoke all compromised credentials
2. Review access logs
3. Notify affected users
4. Document the incident
5. Implement additional safeguards
6. Conduct post-mortem analysis

---

## 📚 Resources

- [OWASP Top 10](https://owasp.org/www-project-top-ten/)
- [ASP.NET Core Security](https://docs.microsoft.com/en-us/aspnet/core/security/)
- [Azure Security Best Practices](https://docs.microsoft.com/en-us/azure/security/)

---

**Last Updated:** June 17, 2026
**Version:** 1.0
