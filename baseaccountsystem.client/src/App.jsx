import './App.css';
import { Routes, Route } from 'react-router-dom';
import Login from "./Pages/Login";
import Welcome from "./Pages/Welcome";
import SessionExpired from './Pages/SessionExpired';
import Unauthenticated from "./Pages/Unauthenticated";
import Dashboard from './Pages/Dashboard';
import Register from './Pages/Register';
import NotFound from './Pages/NotFound';
import AccountConfirmation from './Pages/AccountConfirmation';
import RequestPasswordReset from './Pages/RequestPasswordReset';
import RequestConfirmationEmail from './Pages/RequestConfirmationEmail';
import ConfirmPasswordReset from './Pages/ConfirmPasswordReset';
import ActivityLogs from './Pages/ActivityLogs';
import NewEmailConfirmation from './Pages/NewEmailConfirmation';

function App() {
    return (
        <div className="app-container">
            <Routes>
                <Route index element={<Login />} />
                <Route path="dashboard/:username" element={<Dashboard />} />
                <Route path="register" element={<Register />} />
                <Route path="welcome/:username" element={<Welcome />} />
                <Route path="sessionExpired" element={<SessionExpired />} />
                <Route path="unauthenticated" element={<Unauthenticated />} />
                <Route path="request-confirmation-email" element={<RequestConfirmationEmail />} />
                <Route path="confirm-email" element={<AccountConfirmation />} />
                <Route path="confirm-email-change" element={<NewEmailConfirmation />} />
                <Route path="request-password-reset" element={<RequestPasswordReset />} />
                <Route path="reset-password" element={<ConfirmPasswordReset />} />
                <Route path="admin-logs" element={<ActivityLogs />} />
                <Route path="*" element={<NotFound />} />
            </Routes>
        </div>
    );
}

export default App;