import { QueryClient } from "@tanstack/react-query";

import { ApiError } from "./api/client";

export const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 10_000,
      // Pages that need live data poll explicitly; skip the duplicate refetch burst on window focus.
      refetchOnWindowFocus: false,
      // Never retry client errors (4xx); one retry is enough for transient failures.
      retry: (failureCount, error) => failureCount < 1 && !(error instanceof ApiError && error.status < 500),
    },
  },
});
