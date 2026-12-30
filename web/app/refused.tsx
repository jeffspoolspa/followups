import { Button } from './button';
import { signOut } from './sign-in/actions';

/** In place of a page that can't be shown. */
export const Refused = ({ title, problem }: { title: string; problem: string }) => (
  <form className="panel signin" action={signOut}>
    <h1>{title}</h1>
    <p role="alert">{problem}</p>
    <Button className="pill dark">Sign out</Button>
  </form>
);
