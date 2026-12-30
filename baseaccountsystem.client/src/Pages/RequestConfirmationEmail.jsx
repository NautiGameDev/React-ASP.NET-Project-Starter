import { useState } from 'react';
import { requestConfirmationEmail } from '../services/accountService';

function RequestConfirmationEmail() {
    const [email, setEmail] = useState("");
    const [sysMessage, setSysMessage] = useState("");
    const [errorMessage, setErrorMessage] = useState("");

    const handleSubmit = async (e) => {
        e.preventDefault();
        setSysMessage("");
        setErrorMessage("");

        const isEmail = /^\S+@\S+\.[a-zA-Z]{2,6}$/i;

        if (!isEmail.test(email)) {
            setErrorMessage("Must enter a valid email address");
            return;
        }

        setSysMessage("Sending request for new confirmation email");

        const response = await requestConfirmationEmail(email);

        if (response.status === 200) {
            setSysMessage(response.message);
        }
        else {
            setSysMessage(`Error ${response.status}: ${response.message}`)
        }
    }

  return (
      <div className="page">

          { sysMessage.trim() === "" ? (
              <form onSubmit={(e) => handleSubmit(e)}>
                  <div className="form-header">
                      <h1>Email Confirmation Required</h1>
                  
                  </div>
                  <div className="form-row">
                      {errorMessage}
                  </div>
                  <div className="form-row">
                      <p>To continue, check your email for a confirmation link associated with this account</p>
                      <p>Didn't get a link? Request a new confirmation email below</p>
                  </div>
                  <div className="form-row">
                      <label htmlFor="email">Email Address:</label>
                      <input id="email" type="email" value={email} placeholder="Enter email associated with account" onChange={(e) => setEmail(e.target.value)}></input>
                  </div>
                  <div className="form-btn-container">
                    <button type="submit">Request Confirmation Email</button>
                  </div>
              </form>
          ) : (
            <h2>{sysMessage}</h2>
          )}

      </div>
  );
}

export default RequestConfirmationEmail;