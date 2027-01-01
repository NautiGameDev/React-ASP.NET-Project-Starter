import { useState } from 'react';
import { handleLogin } from '../services/accountService';
import { useNavigate, Link } from 'react-router-dom';
import { useAuth } from "../contexts/authContext";

function Login() {
    const [username, setUsername] = useState("");
    const [password, setPassword] = useState("");


    const [loginError, setLoginError] = useState("");

    const navigate = useNavigate();
    const { login } = useAuth();

    const handleSubmit = async (e) => {
        e.preventDefault();

        if (username.trim() === "") {
            setLoginError("Username required");
            return;
        }
        else if (password.trim() === "") {
            setLoginError("Password required");
            return;
        }

        const response = await handleLogin(username, password);

        if (response.status === 200) {
            login();
            navigate(`/dashboard/${username}`);
        }
        else if (response.status === 403) {
            navigate(`/request-confirmation-email`);
        }
        else {
            setLoginError(`Error ${response.status}: ${response.message}`);
        }
    }

  return (
      <div className="page">           
          <form onSubmit={(e) => handleSubmit(e)} >
              <div className="form-header">
                  <h1>Login</h1>
              </div>
              <div className="form-row">
                  {loginError}
              </div>
              <div className="form-row">
                  <label htmlFor="username">Username:</label>
                  <input type="text" id="username" placeholder="Enter username" autoComplete="username" value={username} onChange={(e) => (setUsername(e.target.value))} ></input>
              </div>
              <div className="form-row">
                  <label htmlFor="password">Password:</label>
                  <input type="password" id="password" placeholder="Enter password" autoComplete="current-password" value={password} onChange={(e) => (setPassword(e.target.value))} ></input>
              </div>
              <div className="form-btn-container">
                  <button type="submit">Login</button>
                <Link to="/register">Create Account</Link>
              </div>
              <div className="form-row">
                  Forgot password? <Link to="/request-password-reset">Reset Password</Link>
              </div>
          </form>
      </div>
  );
}

export default Login;