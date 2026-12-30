'use client';
import { useActionState, useState } from 'react';
import { Button } from '@/app/button';
import { signIn } from './actions';

export function SignIn() {
  const [problem, submit] = useActionState(signIn, '');
  const [email, setEmail] = useState(''); // React clears the form after each try, and the email should stay
  return (
    <form className="panel signin" action={submit}>
      <h1>Sign in</h1>
      <label><span>Email</span><input className="f" name="email" type="email" autoComplete="username" required autoFocus value={email} onChange={e => setEmail(e.target.value)} /></label>
      <label><span>Password</span><input className="f" name="password" type="password" autoComplete="current-password" required /></label>
      <p role="alert">{problem}</p>
      <Button className="pill dark">Sign in</Button>
    </form>
  );
}
