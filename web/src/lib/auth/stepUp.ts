import { useCallback, useRef, useState } from "react";

import { ApiError } from "../api/client";
import { useAuth } from "./AuthContext";

type PendingResolver = (success: boolean) => void;

export type StepUpDialogState = {
  open: boolean;
  submitting: boolean;
  error: string | null;
  submit: (code: string) => Promise<void>;
  cancel: () => void;
};

export function useStepUp(): { run: <T>(action: () => Promise<T>) => Promise<T>; dialog: StepUpDialogState } {
  const { requestStepUp } = useAuth();
  const pendingRef = useRef<PendingResolver | null>(null);
  const [open, setOpen] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const run = useCallback(async <T,>(action: () => Promise<T>): Promise<T> => {
    try {
      return await action();
    } catch (caught) {
      if (caught instanceof ApiError && caught.code === "AUTH_MFA_REQUIRED" && caught.details.stepUpRequired === true) {
        setError(null);
        setOpen(true);
        const confirmed = await new Promise<boolean>((resolve) => {
          pendingRef.current = resolve;
        });
        if (!confirmed) {
          throw caught;
        }
        return await action();
      }
      throw caught;
    }
  }, []);

  const submit = useCallback(
    async (code: string) => {
      setSubmitting(true);
      setError(null);
      try {
        await requestStepUp(code);
        const resolve = pendingRef.current;
        pendingRef.current = null;
        setOpen(false);
        resolve?.(true);
      } catch (caught) {
        setError(caught instanceof Error ? caught.message : "Verification failed");
      } finally {
        setSubmitting(false);
      }
    },
    [requestStepUp],
  );

  const cancel = useCallback(() => {
    const resolve = pendingRef.current;
    pendingRef.current = null;
    setOpen(false);
    setError(null);
    resolve?.(false);
  }, []);

  return { run, dialog: { open, submitting, error, submit, cancel } };
}
