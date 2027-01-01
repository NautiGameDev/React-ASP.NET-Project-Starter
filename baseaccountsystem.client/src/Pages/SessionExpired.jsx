import { useNavigate } from 'react-router-dom';
import { useEffect } from 'react';
import { useAuth } from '../contexts/authContext';

function SessionExpired() {
    const navigate = useNavigate();
    const { isLoggedIn, logout } = useAuth();

    const delayTransition = () => {
        setTimeout(() => {
            navigate("/");
        }, 3000);
    };

    useEffect(() => {
        if (isLoggedIn) {
            logout();
            delayTransition();
        }
        else {
            navigate("/unauthenticated", { replace: true });
        }
       
        
    }, []);

  return (
      <div className="page">
          <h1>Session expired. Returning to login page...</h1>
      </div>
  );
}

export default SessionExpired;